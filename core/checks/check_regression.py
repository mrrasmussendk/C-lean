"""The tests of a fix run on the code before it, in real Git worktrees and through the whole check."""

import os
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
ADAPTER = REPOSITORY / "packages/python/bin/gate-python"
RUNNER = '''import importlib, os, sys, traceback
sys.path.insert(0, "."); sys.path.insert(0, "tests")
cases = []
for name in ("test_price",):
    try:
        module = importlib.import_module(name)
    except Exception:
        cases.append((name, True)); continue
    for key in sorted(k for k in dir(module) if k.startswith("test_")):
        try:
            getattr(module, key)(); cases.append((key, False))
        except Exception:
            cases.append((key, True))
body = "".join(f'<testcase classname="tests.test_price" name="{n}" time="0">{"<failure/>" if f else ""}</testcase>' for n, f in cases)
open(os.environ["GATE_JUNIT"], "w").write(f"<testsuite>{body}</testsuite>")
sys.exit(any(f for _, f in cases))
'''
BUGGY = "def total(price: int, count: int) -> int:\n    return price + count\n"
FIXED = "def total(price: int, count: int) -> int:\n    return price * count\n"
OLD_TEST = "from price import total\n\n\ndef test_two() -> None:\n    assert total(2, 2) == 4\n"
PROOF = OLD_TEST + "\n\ndef test_three() -> None:\n    assert total(3, 3) == 9\n"
NO_PROOF = OLD_TEST + "\n\ndef test_zero() -> None:\n    assert total(0, 0) == 0\n"
UNLOADABLE = PROOF.replace("import total", "import total, helper")
RECORD = "id: c1\nreason: {}\nactor: marc\ndelta: {{add: [], remove: []}}\ntests: {{modify: [], delete: []}}\n"


class RegressionChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="gate-regression-")
        self.addCleanup(scratch.cleanup)
        self.scratch = Path(scratch.name)
        self.root = self.scratch / "project"
        self.root.mkdir()
        self.git("init", "--quiet")
        self.write("gate.yaml", self.config("block"))
        self.write("architecture.yaml", "components:\n  - name: app\n    paths: ['*.py']\n")
        self.write("run.py", RUNNER)
        self.write("price.py", BUGGY)
        self.write("tests/test_price.py", OLD_TEST)
        self.commit("base")
        self.base = self.git("rev-parse", "HEAD").stdout.strip()

    def config(self, regression):
        return (
            "spec: 1.0\nlanguages: [python]\nimplementers: [bot]\nprotected: [gate.yaml]\n"
            f"packages:\n  python:\n    command: {ADAPTER}\n"
            "paths:\n  tests: ['tests/**']\n  excluded: ['run.py']\n"
            f"tests:\n  regression: {regression}\n  commands:\n    python: python3 run.py\n"
        )

    def write(self, path, text):
        target = self.root / path
        target.parent.mkdir(exist_ok=True)
        target.write_text(text)

    def git(self, *args):
        return subprocess.run(["git", "-c", "user.name=Tester", "-c", "user.email=t@example.org", *args],
                              cwd=self.root, check=True, timeout=10, capture_output=True, text=True)

    def commit(self, message):
        self.git("add", ".")
        self.git("commit", "-qm", message)

    def change(self, reason, tests, code=FIXED):
        self.write("changes/c1.yaml", RECORD.format(reason))
        self.commit("record")
        self.write("price.py", code)
        self.write("tests/test_price.py", tests)
        self.commit("work")

    def check(self):
        result = subprocess.run([str(GATE), "check", "--stage", "tests", "--base", self.base], cwd=self.root,
                                env={**os.environ, "TMPDIR": str(self.scratch)}, capture_output=True, text=True, timeout=60)
        self.assertIn(result.returncode, (0, 1), result.stdout + result.stderr)
        return result.stdout

    @property
    def evidence(self):
        return self.root / ".gate/out/python/regression.xml"

    def test_a_test_that_fails_on_the_old_code_is_proof(self):
        self.change("fix", PROOF)
        self.assertNotIn("C4.regression", self.check())
        self.assertIn('name="test_three" time="0"><failure/>', self.evidence.read_text())

    def test_a_test_that_passes_on_the_old_code_is_not(self):
        self.change("fix", NO_PROOF)
        self.assertIn("none of its tests fails on the code before the fix", self.check())

    def test_a_test_that_cannot_load_on_the_old_code_is_no_evidence(self):
        self.change("fix", UNLOADABLE, FIXED + "\n\ndef helper() -> int:\n    return total(1, 1)\n")
        self.assertIn("could not run on the code before the fix", self.check())

    def test_a_fix_without_a_test_is_told_so(self):
        self.change("fix", OLD_TEST)
        self.assertIn("touches no test", self.check())

    def test_the_base_checkout_is_put_back(self):
        self.change("fix", PROOF)
        self.check()
        trees = [line.split(" ", 1)[1] for line in self.git("worktree", "list", "--porcelain").stdout.splitlines()
                 if line.startswith("worktree ")]
        base = [tree for tree in trees if Path(tree) != self.root and (Path(tree) / "price.py").read_text() == BUGGY]
        self.assertEqual(1, len(base))
        self.assertEqual(OLD_TEST, (Path(base[0]) / "tests/test_price.py").read_text())

    def test_only_a_fix_pays_for_the_run_and_old_evidence_is_dropped(self):
        self.change("fix", PROOF)
        self.check()
        self.assertTrue(self.evidence.exists())
        self.write("changes/c1.yaml", RECORD.format("feature"))
        self.commit("not a fix after all")
        self.assertNotIn("C4.regression", self.check())
        self.assertFalse(self.evidence.exists())

    def test_it_can_be_switched_off(self):
        self.write("gate.yaml", self.config("off"))
        self.change("fix", NO_PROOF)
        self.assertNotIn("C4.regression", self.check())
        self.assertFalse(self.evidence.exists())

    def test_a_survivor_names_what_changed_and_the_test_to_strengthen(self):
        self.change("feature", OLD_TEST, FIXED.replace("price * count", "price * count if count >= 1 else 0"))
        output = self.check()
        self.assertIn("the code becomes", output)
        self.assertIn("test_two", output)


if __name__ == "__main__":
    unittest.main()
