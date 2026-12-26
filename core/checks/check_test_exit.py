"""Verify test command exits against the reports collected from real Git worktrees."""

import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
ADAPTER = REPOSITORY / "packages/python/bin/gate-python"
SAMPLE = REPOSITORY / "packages/python/checks/samples/unit"
EMPTY = "<testsuite/>"
GREEN = '<testsuite><testcase name="first"/></testsuite>'


class TestCommandExits(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="gate-exits-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name) / "project"
        self.root.mkdir()
        self.git("init", "--quiet")
        (self.root / "gate.yaml").write_text(
            "spec: 1.0\nlanguages: [python]\nimplementers: [bot]\nprotected: [gate.yaml]\n"
            f"packages:\n  python:\n    command: {ADAPTER}\n"
            "paths:\n  tests: ['test_*.py']\ntests:\n  commands:\n    python: sh suite.sh\n"
        )
        (self.root / "architecture.yaml").write_text("components:\n  - name: app\n    paths: ['*.py']\n")

    def git(self, *args):
        subprocess.run(["git", "-c", "user.name=Tester", "-c", "user.email=t@example.org", *args],
                       cwd=self.root, check=True, timeout=10)

    def commit_suite(self, xml, code):
        (self.root / "suite.sh").write_text(f"""echo '{xml}' > "$GATE_JUNIT"
echo runner-output >&2
exit {code}
""")
        self.git("add", ".")
        self.git("commit", "-qm", "test suite")

    def check(self, expected):
        result = subprocess.run(
            [str(GATE), "check", "--stage", "tests", "--base", "HEAD^"],
            cwd=self.root, env={**os.environ, "TMPDIR": str(self.root.parent)},
            capture_output=True, text=True, timeout=30,
        )
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result

    def test_failed_head_command_cannot_pass_with_green_report(self):
        self.commit_suite(EMPTY, 0)
        self.commit_suite(GREEN, 7)
        result = self.check(2)
        self.assertIn("exited with code 7", result.stderr)
        self.assertIn("runner-output", result.stderr)

    def test_failed_base_command_cannot_pass_with_empty_report(self):
        self.commit_suite(EMPTY, 2)
        self.commit_suite(GREEN, 0)
        self.assertIn("exited with code 2", self.check(2).stderr)

    def test_partial_report_cannot_explain_failed_command(self):
        self.commit_suite(GREEN, 0)
        self.commit_suite("<testsuite><testcase><failure/>", 1)
        self.assertIn("exited with code 1", self.check(2).stderr)

    def test_reported_failures_still_go_to_c4(self):
        self.commit_suite(EMPTY, 0)
        self.commit_suite('<testsuite><testcase name="first"><failure/></testcase></testsuite>', 1)
        self.assertIn("C4.failing", self.check(1).stdout)

    def test_trx_failure_also_explains_nonzero_exit(self):
        self.commit_suite(GREEN, 0)
        self.commit_suite('<TestRun><Results><UnitTestResult testName="first" outcome="Failed"/></Results></TestRun>', 1)
        self.assertIn("C4.failing", self.check(1).stdout)

    def timed_suite(self, seconds, traced=60, plain_result="", trace_result=""):
        self.commit_suite('<testsuite><testcase name="first" time="2"/></testsuite>', 0)
        shutil.copy(SAMPLE / "calc.py", self.root)
        (self.root / "suite.sh").write_text(f"""set -eu
seconds={seconds}
result='{plain_result}'
if grep -q '_gate_mutant' calc.py || test -n "$GATE_MUTANT_REACHED"; then
    seconds={traced}
    result='{trace_result}'
fi
if test -n "$GATE_MUTANT"; then result='<failure/>'; fi
echo "<testsuite><testcase name='first' time='$seconds'>$result</testcase></testsuite>" > "$GATE_JUNIT"
""")
        self.git("add", ".")
        self.git("commit", "-qm", "add timed function")

    def test_instrumentation_is_excluded_at_the_budget_boundary(self):
        self.timed_suite(7)
        self.check(0)
        out = self.root / ".gate/out/python"
        self.assertIn("time='7'", (out / "tests.xml").read_text())
        self.assertIn("time='60'", (out / "instrumented.xml").read_text())
        self.assertTrue(json.loads((out / "mutants.json").read_text())["switched"])
        self.assertTrue((out / "traces.json").exists())
        mutants = json.loads((out / "mutation.json").read_text())["files"]["calc.py"]["mutants"]
        self.assertEqual(["Killed"], [m["status"] for m in mutants])

    def test_mutation_history_never_replaces_a_test_run(self):
        self.timed_suite(2)
        self.check(0)
        out = self.root / ".gate/out/python"
        matrix = (out / "mutation.json").read_bytes()
        times = out / "mutation-times.json"
        previous = json.loads(times.read_text())
        self.assertEqual(1, len(previous))
        hint = next(iter(previous.values()))
        self.assertGreater(hint["seconds"], 0)
        hint["timeout"] = True
        times.write_text(json.dumps(previous))
        self.check(0)
        self.assertEqual(matrix, (out / "mutation.json").read_bytes())
        self.assertFalse(next(iter(json.loads(times.read_text()).values()))["timeout"])

    def test_a_slower_existing_test_is_reported_and_does_not_block(self):
        self.timed_suite(8, traced=1)
        result = self.check(0)
        self.assertIn("report C4.slower", result.stdout)
        self.assertIn("take 6 s longer", result.stdout)
        self.assertNotIn("C4.budget", result.stdout)

    def test_plain_failure_cannot_be_masked_by_the_switched_build(self):
        self.timed_suite(2, traced=2, plain_result="<failure/>")
        self.assertIn("C4.failing", self.check(1).stdout)
        report = json.loads((self.root / ".gate/out/python/mutation.json").read_text())
        self.assertFalse(report["files"])

    def test_broken_instrumentation_is_a_tooling_error(self):
        self.timed_suite(2, trace_result="<failure/>")
        self.assertIn("instrumented", self.check(2).stderr)

    def test_failing_mutant_run_is_still_a_kill(self):
        self.commit_suite(EMPTY, 0)
        shutil.copy(SAMPLE / "calc.py", self.root)
        shutil.copy(SAMPLE / "tests/test_calc.py", self.root)
        (self.root / "suite.sh").write_text(f'"{ADAPTER}" unittest\n')
        self.git("add", ".")
        self.git("commit", "-qm", "add tested function")
        self.check(0)
        report = json.loads((self.root / ".gate/out/python/mutation.json").read_text())
        mutants = report["files"]["calc.py"]["mutants"]
        self.assertEqual(["Killed"], [mutant["status"] for mutant in mutants])

    def isolated_suite(self, partial=False):
        config = self.root / "gate.yaml"
        config.write_text(config.read_text().replace("  commands:", "  isolated_files: [python]\n  commands:"))
        self.commit_suite(EMPTY, 0)
        shutil.copy(SAMPLE / "calc.py", self.root)
        (self.root / "wrapper.py").write_text("from calc import add\n")
        (self.root / "test_import.py").write_text("from wrapper import add\n")
        (self.root / "test_dynamic.py").write_text("pass\n")
        (self.root / "test_other.py").write_text("pass\n")
        # Simulate the file-hit protocol independently of any particular test framework.
        (self.root / "suite.sh").write_text(r"""set -eu
if test -n "$GATE_MUTANT_REACHED"; then
    id=$(python3 -c 'import _gate_mutant; print(_gate_mutant.IDS[0])')
    echo "$id" > "$GATE_MUTANT_REACHED"
    printf '{"id":"%s","root":"/repo","file":"/repo/test_dynamic.py"}\n' "$id" > "$GATE_MUTANT_FILES"
fi
files=${GATE_TEST_FILES:-test_dynamic.py test_import.py test_other.py}
if test -n "$GATE_MUTANT"; then
    echo "$files" >> "$TMPDIR/calls"
    if test -n "$GATE_TEST_FILES" && test -f partial; then files=; fi
fi
echo '<testsuite>' > "$GATE_JUNIT"
for file in $files; do
    failure=""
    if test -n "$GATE_MUTANT" && test "$file" != test_other.py; then failure='<failure/>'; fi
    echo "<testcase file='/repo/$file' name='$file'>$failure</testcase>" >> "$GATE_JUNIT"
done
echo '</testsuite>' >> "$GATE_JUNIT"
""")
        if partial:
            (self.root / "partial").touch()
        self.git("add", ".")
        self.git("commit", "-qm", "isolated test files")
        self.check(0)
        out = self.root / ".gate/out/python"
        mutant = json.loads((out / "mutation.json").read_text())["files"]["calc.py"]["mutants"][0]
        self.assertEqual(["test_dynamic.py", "test_import.py"] if partial else ["test_dynamic.py"], mutant["killedBy"])
        return json.loads((out / "selection.json").read_text())[0], (self.root.parent / "calls").read_text().splitlines()

    def commit_blocked_change(self, *options):
        """A change without a record, which the history alone blocks, in a full check."""
        self.timed_suite(2)
        result = subprocess.run([str(GATE), "check", "--base", "HEAD^", *options], cwd=self.root,
                                env={**os.environ, "TMPDIR": str(self.root.parent)}, capture_output=True, text=True, timeout=30)
        self.assertEqual(1, result.returncode, result.stdout + result.stderr)
        self.assertIn("block C1.record", result.stdout)
        return result.stdout

    def test_a_change_the_history_blocks_runs_no_mutants(self):
        out = self.root / ".gate/out/python"
        out.mkdir(parents=True)
        for stale in ("mutation.json", "traces.json"):
            (out / stale).write_text('{"files": {}}')
        output = self.commit_blocked_change()
        self.assertIn("C4.deferred", output)
        self.assertNotIn("C4.report", output)
        self.assertTrue((out / "tests.xml").exists())
        self.assertFalse((out / "mutation.json").exists(), "a stale matrix must not pass for this change's")
        self.assertFalse((out / "traces.json").exists())

    def test_keep_going_runs_the_mutants_of_a_blocked_change(self):
        self.assertNotIn("C4.deferred", self.commit_blocked_change("--keep-going"))
        self.assertTrue((self.root / ".gate/out/python/mutation.json").exists())

    def commit_slow_change(self, *options):
        """A change that only the runtime budget blocks, in a full check."""
        self.commit_suite(EMPTY, 0)
        record = self.root / "changes/slow.yaml"
        record.parent.mkdir(exist_ok=True)
        record.write_text("id: slow\nreason: feature\nactor: tester\nacceptance: [the sum is right]\n"
                          "delta: {add: [], remove: []}\ntests: {modify: [], delete: []}\n")
        self.git("add", ".")
        self.git("commit", "-qm", "record")
        self.timed_suite(60)
        result = subprocess.run([str(GATE), "check", "--base", "HEAD~3", *options], cwd=self.root,
                                env={**os.environ, "TMPDIR": str(self.root.parent)}, capture_output=True, text=True, timeout=30)
        self.assertEqual(1, result.returncode, result.stdout + result.stderr)
        self.assertEqual(["block C4.budget .gate/out"], [line for line in result.stdout.splitlines() if line.startswith("block")])
        return result.stdout

    def test_a_change_over_the_budget_runs_no_mutants(self):
        output = self.commit_slow_change()
        self.assertIn("because C4.budget already blocks", output)
        self.assertFalse((self.root / ".gate/out/python/mutation.json").exists())

    def test_keep_going_runs_the_mutants_of_a_change_over_the_budget(self):
        self.assertNotIn("C4.deferred", self.commit_slow_change("--keep-going"))
        self.assertTrue((self.root / ".gate/out/python/mutation.json").exists())

    def settled_suite(self):
        """Both test files kill the only mutant, and the base has them already. Answers the runs that took."""
        config = self.root / "gate.yaml"
        config.write_text(config.read_text().replace("  commands:", "  isolated_files: [python]\n  commands:"))
        shutil.copy(SAMPLE / "calc.py", self.root)
        for name in ("test_a.py", "test_b.py"):
            (self.root / name).write_text("from calc import add\n")
        (self.root / "suite.sh").write_text(r"""set -eu
if test -n "$GATE_MUTANT_REACHED"; then
    id=$(python3 -c 'import _gate_mutant; print(_gate_mutant.IDS[0])')
    for file in test_a.py test_b.py; do
        echo "$id" >> "$GATE_MUTANT_REACHED"
        printf '{"id":"%s","root":"/repo","file":"/repo/%s"}\n' "$id" "$file" >> "$GATE_MUTANT_FILES"
    done
fi
test -z "$GATE_MUTANT" || echo "$GATE_TEST_FILES" >> "$TMPDIR/calls"
echo '<testsuite>' > "$GATE_JUNIT"
for file in ${GATE_TEST_FILES:-test_a.py test_b.py}; do
    echo "<testcase file='/repo/$file' name='$file'>${GATE_MUTANT:+<failure/>}</testcase>" >> "$GATE_JUNIT"
done
echo '</testsuite>' >> "$GATE_JUNIT"
""")
        self.git("add", ".")
        self.git("commit", "-qm", "two test files")
        (self.root / "calc.py").write_text((self.root / "calc.py").read_text().replace("left + right", "right + left"))
        self.git("commit", "-qam", "change the tested line")
        with patch.dict(os.environ, DOTNET_PROCESSOR_COUNT="1"):
            self.check(0)
        report = json.loads((self.root / ".gate/out/python/mutation.json").read_text())
        return report["files"]["calc.py"]["mutants"][0], (self.root.parent / "calls").read_text().splitlines()

    def test_a_kill_by_an_existing_test_settles_the_mutant(self):
        mutant, calls = self.settled_suite()
        self.assertEqual("Killed", mutant["status"])
        self.assertEqual(["test_a.py"], calls)

    def test_only_the_files_that_reached_the_mutant_run(self):
        decision, calls = self.isolated_suite()
        self.assertEqual(["test_dynamic.py"], calls)
        self.assertEqual(calls[0].split(), decision["files"])
        self.assertFalse(decision["fullSuite"])

    def test_partial_isolated_run_retries_every_test_and_records_fallback(self):
        decision, calls = self.isolated_suite(partial=True)
        self.assertEqual(["test_dynamic.py", "test_dynamic.py test_import.py test_other.py"], calls)
        self.assertTrue(decision["fullSuite"])
        self.assertIn("expected tests", decision["reason"])

    def test_switched_runs_keep_all_killers_and_only_the_suite_trace(self):
        self.commit_suite(EMPTY, 0)
        (self.root / "architecture.yaml").write_text(
            "components:\n  - name: app\n    paths: ['calc.py']\n  - name: store\n    paths: ['store.py']\n"
        )
        (self.root / "store.py").write_text("def identity(x):\n    return x\n")
        (self.root / "calc.py").write_text(
            "from store import identity\n"
            "def calc(x):\n    return identity(x + 2 + 0)\n"
            "def unused(x):\n    return x + 3\n"
        )
        (self.root / "test_calc.py").write_text(
            "import unittest\nfrom calc import calc\n"
            "class Tests(unittest.TestCase):\n"
            "    def test_a(self):\n        self.assertEqual(calc(3), 5)\n"
            "    def test_b(self):\n        self.assertEqual(calc(4), 6)\n"
        )
        (self.root / "suite.sh").write_text(f'"{ADAPTER}" unittest\n')
        self.git("add", ".")
        self.git("commit", "-qm", "cover two of three mutants")
        self.assertIn("C4.survivor", self.check(1).stdout)
        out = self.root / ".gate/out/python"
        mutants = json.loads((out / "mutation.json").read_text())["files"]["calc.py"]["mutants"]
        self.assertEqual(["Killed", "Survived", "NoCoverage"], [m["status"] for m in mutants])
        self.assertEqual(["test_calc.Tests.test_a", "test_calc.Tests.test_b"], mutants[0]["killedBy"])
        decisions = json.loads((out / "selection.json").read_text())
        self.assertEqual([m["id"] for m in mutants], [d["mutant"] for d in decisions])
        self.assertTrue(all(d["fullSuite"] for d in decisions))
        edges = (out / "trace-edges.jsonl").read_text().splitlines()
        self.assertEqual([{"from": "app", "to": "store"}], list(map(json.loads, edges)))

        # Give the survivor first priority. Neither the matrix nor the selection report follows dispatch order.
        history = out / "mutation-times.json"
        hints = json.loads(history.read_text())
        self.assertEqual({m["id"] for m in mutants[:2]}, set(hints))
        hints[mutants[1]["id"]]["timeout"] = True
        history.write_text(json.dumps(hints))
        self.assertIn("C4.survivor", self.check(1).stdout)
        self.assertEqual(mutants, json.loads((out / "mutation.json").read_text())["files"]["calc.py"]["mutants"])
        self.assertEqual(decisions, json.loads((out / "selection.json").read_text()))


if __name__ == "__main__":
    unittest.main()
