"""The slow part of a check: stored results are used for the same code only, and the background hook gets them ready."""
import json
import os
import subprocess
import tempfile
import threading
import time
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
ADAPTER = REPOSITORY / "packages/python/bin/gate-python"
CODE = "def total(a: int, b: int) -> int:\n    return a + b\n"
TEST = "import unittest\nfrom app import total\n\n\nclass Tests(unittest.TestCase):\n    def test_total(self):\n        self.assertEqual(total(2, 3), {sum})\n"
WEAK = TEST.replace("assertEqual(total(2, 3), {sum})", "assertTrue(total(0, 0) >= 0)")
AGAIN = "its results are used again"


class AheadChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="ahead-check-", ignore_cleanup_errors=True)
        self.addCleanup(scratch.cleanup)
        self.scratch = Path(scratch.name).resolve()
        self.root = self.scratch / "project"
        self.root.mkdir()
        self.runs = self.scratch / "runs"
        self.write("gate.yaml",
                   "spec: 1.0\nlanguages: [python]\nimplementers: [bot]\nprotected: [gate.yaml]\n"
                   f"packages:\n  python:\n    command: {ADAPTER}\npaths:\n  tests: ['test_*.py']\n"
                   f"tests:\n  commands:\n    python: echo run >> {self.runs}; sleep ${{SLOW:-0}}; {ADAPTER} unittest\n")
        self.write("architecture.yaml", "components:\n  - name: app\n    paths: ['*.py']\n")
        self.write(".gitignore", ".gate/*\n!.gate/*.yaml\n")
        self.write("app.py", "NAME = 'app'\n")
        self.git("init", "-q", "-b", "main")
        self.commit("Base")
        self.git("update-ref", "refs/remotes/origin/main", "HEAD")

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def git(self, *args):
        subprocess.run(["git", "-c", "user.name=Dana", "-c", "user.email=d@example.invalid", *args], cwd=self.root, check=True, capture_output=True, timeout=10)

    def commit(self, message):
        self.git("add", ".")
        self.git("commit", "-qm", message)

    def work(self, test=TEST.format(sum=5), code=CODE):
        self.write("app.py", code)
        self.write("test_app.py", test)
        self.commit("Work")

    def run_gate(self, *args, event=None, **variables):
        return subprocess.run([GATE, *args], input=json.dumps(event or {}), capture_output=True, text=True, timeout=60, cwd=self.root,
                              env=os.environ | {"TMPDIR": str(self.scratch)} | variables)

    def check(self, *args, expected=0, **variables):
        """What the check said, and how many times it ran the tests."""
        before = self.count()
        done = self.run_gate("check", "--stage", "tests", *args, **variables)
        self.assertEqual(expected, done.returncode, done.stdout + done.stderr)
        return done.stdout + done.stderr, self.count() - before

    def count(self):
        return len(self.runs.read_text().splitlines()) if self.runs.exists() else 0

    def ahead(self, expected=0, name="PostToolUse", **variables):
        event = {"hook_event_name": name, "cwd": str(self.root), "session_id": "s-1", "tool_name": "Bash"}
        done = self.run_gate("hook", "--ahead", event=event, **variables)
        self.assertEqual(expected, done.returncode, done.stdout + done.stderr)
        return done.stderr

    def report(self):
        return json.loads((self.root / ".gate/out/python/mutation.json").read_text())

    def test_the_same_code_is_tested_once(self):
        self.work()
        first, runs = self.check()
        report = self.report()
        self.assertGreater(runs, 3)
        self.assertNotIn(AGAIN, first)
        second, runs = self.check()
        self.assertEqual(0, runs)
        self.assertIn(AGAIN, second)
        self.assertEqual(report, self.report())
        self.assertGreater(self.check("--fresh")[1], 3)

    def test_other_code_tests_or_settings_are_tested_again(self):
        self.work()
        self.check()
        config = (self.root / "gate.yaml").read_text()
        for name, text in (("app.py", CODE.replace("a + b", "b + a")), ("test_app.py", TEST.format(sum="2 + 3")), ("data.txt", "x"), ("gate.yaml", config + "rules: {}\n")):
            with self.subTest(name):
                self.write(name, text)
                self.commit(name)
                self.assertGreater(self.check()[1], 2)
                self.assertEqual(0, self.check()[1])

    def test_the_gates_own_files_are_judged_again_without_running_a_test(self):
        self.work(test=WEAK)
        self.assertIn("C4.survivor", self.check(expected=1)[0])
        survivor = next(m for m in self.report()["files"]["app.py"]["mutants"] if m["status"] == "Survived")
        self.git("config", "user.name", "Dana")
        for mutant in [m for m in self.report()["files"]["app.py"]["mutants"] if m["status"] == "Survived"]:
            self.assertEqual(0, self.run_gate("tests", "waive", mutant["id"], "--because", "No difference").returncode)
        self.commit("Waive")
        output, runs = self.check()
        self.assertEqual(0, runs)
        self.assertNotIn(f"block C4.survivor app.py:{survivor['location']['start']['line']}", output)

    def test_a_red_suite_is_not_stored(self):
        self.work(test=TEST.format(sum=6))
        for _ in range(2):
            output, runs = self.check(expected=1)
            self.assertIn("C4.failing", output)
            self.assertGreater(runs, 0)

    def test_a_record_that_says_fix_adds_the_missing_run_only(self):
        self.work()
        self.check()
        self.write("changes/a.yaml", "id: a\nreason: fix\nactor: Dana\nacceptance:\n  - It adds\n")
        self.commit("Record")
        self.assertEqual(1, self.check()[1])
        self.assertTrue((self.root / ".gate/out/python/regression.xml").exists())
        self.assertEqual(0, self.check()[1])

    def test_a_commit_is_checked_ahead_and_the_check_finds_the_results(self):
        self.work()
        self.assertNotIn("C4", self.ahead())
        self.assertGreater(self.count(), 3)
        self.assertEqual(0, self.check()[1])

    def test_the_hook_reads_the_commit_and_not_the_edit_in_progress(self):
        self.work()
        self.write("app.py", "def total(:\n")
        self.assertNotIn("C4", self.ahead())
        self.write("app.py", CODE)
        self.assertEqual(0, self.check()[1])

    def test_files_git_ignores_do_not_hide_the_results(self):
        self.write(".gitignore", ".gate/*\n!.gate/*.yaml\nmade.py\n")
        self.write("made.py", "from app import total\n\n\ndef twice(a: int) -> int:\n    return total(a, a)\n")
        self.work()
        self.ahead()
        self.assertEqual(0, self.check()[1])

    def test_a_stray_file_does_not_hide_the_results(self):
        self.work()
        self.write("notes.txt", "todo")
        self.ahead()
        self.assertEqual(0, self.check()[1])

    def test_uncommitted_edits_do_not_take_the_results_of_the_commit(self):
        self.work()
        self.check()
        self.write("more.py", "from app import total\n\n\ndef twice(a: int) -> int:\n    return total(a, a)\n")
        self.assertGreater(self.check()[1], 0)

    def test_the_agent_is_told_once_what_will_block(self):
        self.work(test=WEAK)
        self.assertIn("C4.survivor app.py", self.ahead(expected=2))
        runs = self.count()
        self.ahead()
        self.assertEqual(runs, self.count())
        self.write("notes.txt", "x")
        self.commit("Unrelated")
        self.assertNotIn("C4", self.ahead())
        self.assertGreater(self.count(), runs)

    def test_a_session_start_measures_the_base(self):
        self.ahead(name="SessionStart")
        self.assertEqual(1, self.count())
        self.ahead(name="SessionStart")
        self.assertEqual(1, self.count())
        self.work()
        with_base = self.check()[1]
        self.assertEqual(with_base + 1, self.check("--fresh")[1])

    def test_it_can_be_turned_off(self):
        self.write("gate.yaml", (self.root / "gate.yaml").read_text() + "hooks:\n  ahead: false\n")
        self.work()
        self.ahead()
        self.assertEqual(0, self.count())
        self.write("gate.yaml", (self.root / "gate.yaml").read_text().replace("ahead: false", "ahead: maybe"))
        self.assertIn("hooks.ahead must be true or false", self.check(expected=2)[0])

    def begin(self, **variables):
        """The hook in the background, once its tests run."""
        found = {}
        before = self.count()
        thread = threading.Thread(target=lambda: found.update(code=self.background(**variables)))
        thread.start()
        while self.count() == before:
            time.sleep(0.05)
        return thread, found

    def background(self, **variables):
        event = {"hook_event_name": "PostToolUse", "cwd": str(self.root), "session_id": "s-1", "tool_name": "Bash"}
        return self.run_gate("hook", "--ahead", event=event, **variables).returncode

    def test_a_check_waits_for_the_one_that_runs_on_the_same_commit(self):
        self.work()
        thread, found = self.begin(SLOW="0.3")
        output, _ = self.check()
        thread.join()
        self.assertEqual(0, found["code"])
        self.assertIn("waiting for the check", output)
        self.assertIn(AGAIN, output)

    def test_a_newer_commit_stops_the_older_check(self):
        self.work()
        thread, found = self.begin(SLOW="20")
        self.write("app.py", CODE.replace("a + b", "b + a"))
        self.commit("Newer")
        started = time.time()
        self.assertNotIn("C4", self.ahead())
        thread.join()
        self.assertLess(time.time() - started, 15)
        self.assertNotIn(found["code"], (0, 2))
        self.assertEqual(0, self.check()[1])


if __name__ == "__main__":
    unittest.main()
