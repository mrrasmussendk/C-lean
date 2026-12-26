"""Real Git moves keep rule evidence and narrow only the mutation command."""

import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
ADAPTER = REPOSITORY / "packages/python/bin/gate-python"
SOURCE = "def add(x):\n    return x + 1\n"


class FileMoves(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="gate-moves-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name) / "project"
        self.root.mkdir()
        self.out = self.root / ".gate/out/python"
        self.git("init", "--quiet")
        self.git("config", "diff.renames", "false")
        (self.root / "gate.yaml").write_text(
            "spec: 1.0\nlanguages: [python]\nimplementers: [Mover]\nprotected: [old.py, new.py]\n"
            f"packages:\n  python:\n    command: {ADAPTER}\n"
            "paths:\n  tests: ['test_*.py']\ntests:\n  commands:\n    python: sh suite.sh\n"
        )
        (self.root / "architecture.yaml").write_text("components:\n  - name: app\n    paths: ['**/*.py']\n")
        (self.root / "suite.sh").write_text(
            """echo '<testsuite><testcase name="first"/></testsuite>' > "$GATE_JUNIT"\n"""
        )

    def git(self, *args):
        subprocess.run(["git", "-c", "user.name=Mover", "-c", "user.email=m@example.org", *args],
                       cwd=self.root, check=True, timeout=10)

    def commit(self, name):
        self.git("add", ".")
        self.git("commit", "-qm", name)

    def gate(self, *args, expected=0):
        result = subprocess.run([str(GATE), *args], cwd=self.root, capture_output=True, text=True,
                                env={**os.environ, "TMPDIR": str(self.root.parent)}, timeout=45)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout

    def test_move_only_keeps_both_paths_and_custom_rules_and_nightly(self):
        rules = self.root / ".gate/rules"
        rules.mkdir(parents=True)
        (rules / "NO-ADD.yaml").write_text(
            'id: NO-ADD\ndefinition: Check moved code\nseverity: block\nfiles: ["new.py"]\n'
            'pattern: "return x"\nmessage: Destination rule\n'
        )
        (self.root / "old.py").write_text(SOURCE)
        self.commit("source")
        self.git("mv", "old.py", "new.py")
        self.commit("move")
        result = self.gate("check", "--base", "HEAD^", "--stage", "rules", expected=1)
        self.assertIn("HD02 old.py", result)
        self.assertIn("HD02 new.py", result)
        self.assertIn("NO-ADD new.py", result)
        self.assertEqual("lines: []", (self.out / "lines.yaml").read_text().strip())
        self.assertEqual([], json.loads((self.out / "mutants.json").read_text())["mutants"])
        self.assertTrue((self.out / "instrumented.xml").exists())
        self.assertTrue((self.root / ".gate/base/python/tests.xml").exists())
        self.gate("tests", "nightly")
        nightly = self.root / ".gate/nightly/python/mutants.json"
        self.assertEqual(["new.py"] * 2, [m["file"] for m in json.loads(nightly.read_text())["mutants"]])

    def test_folder_move_keeps_only_the_edited_line_and_all_new_files(self):
        (self.root / "old").mkdir()
        code = SOURCE + "".join(f"# unique padding {i}\n" for i in range(25)) + "def sub(x):\n    return x - 1\n"
        for name in ("calc.py", "untouched.py"):
            (self.root / "old" / name).write_text(code if name == "calc.py" else SOURCE)
        self.commit("source")
        self.git("mv", "old", "new folder")
        (self.root / "new folder/calc.py").write_text(code.replace("x - 1", "x - 2"))
        (self.root / "fresh.py").write_text("def multiply(x):\n    return x * 2\n")
        self.commit("move and edit")
        self.gate("check", "--base", "HEAD^", "--stage", "tests", expected=1)
        mutants = json.loads((self.out / "mutants.json").read_text())["mutants"]
        self.assertCountEqual([("new folder/calc.py", 29), ("fresh.py", 2)] * 2,
                              [(m["file"], m["line"]) for m in mutants])

    def test_copy_and_test_promoted_to_production_keep_full_scope(self):
        (self.root / "kept.py").write_text(SOURCE)
        (self.root / "test_old.py").write_text(SOURCE.replace("x + 1", "x - 1"))
        self.commit("source")
        (self.root / "copy.py").write_text(SOURCE)
        self.git("mv", "test_old.py", "production.py")
        self.commit("copy and promote")
        self.gate("check", "--base", "HEAD^", "--stage", "tests", expected=1)
        mutants = json.loads((self.out / "mutants.json").read_text())["mutants"]
        self.assertCountEqual(["production.py", "copy.py"] * 2, [m["file"] for m in mutants])


if __name__ == "__main__":
    unittest.main()
