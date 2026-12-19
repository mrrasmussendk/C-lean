"""Verify test command exits against the reports collected from real Git worktrees."""

import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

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

    def test_fast_instrumentation_cannot_hide_a_real_runtime_increase(self):
        self.timed_suite(8, traced=1)
        result = self.check(1)
        self.assertIn("C4.budget", result.stdout)
        self.assertIn("adds 6 s", result.stdout)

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


if __name__ == "__main__":
    unittest.main()
