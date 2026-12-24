"""The finish check against architecture.yaml: where files belong and which components may depend on each other."""
import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
ARCHITECTURE = """components:
  - {name: entry, paths: ["app.py"], effect: true}
  - {name: adapters, paths: ["adapters/**"], effect: true}
  - {name: core, paths: ["core/**"]}
edges:
  - {from: entry, to: core}
  - {from: adapters, to: core}
"""
LAYOUT = """structure:
  - path: .
    required: [app.py, core/]
    allowed: [adapters/, "*.md", "*.yaml", ".*", ".*/"]
"""
APP = "from core.tax import taxed\n\n\ndef total(amount: int) -> int:\n    return taxed(amount) + 1\n"
TAX = "def taxed(amount: int) -> int:\n    return amount + amount\n"
STORE = "def stored(amount: int) -> int:\n    return amount\n"
REACHES_OUT = "from adapters.store import stored\n\n\ndef taxed(amount: int) -> int:\n    return stored(amount) + amount\n"


class FinishChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="finish-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name).resolve()
        for name, text in (("app.py", APP), ("core/tax.py", TAX), ("adapters/store.py", STORE)):
            self.write(name, text)
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.name", "Dana Developer")
        self.git("config", "user.email", "dana@example.invalid")
        self.run_gate("init", "--root", self.root)
        self.write("architecture.yaml", ARCHITECTURE + LAYOUT)
        self.base()

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.root, check=True, capture_output=True, timeout=10)

    def base(self):
        self.git("add", ".")
        self.git("commit", "-qm", "Base")
        self.git("update-ref", "refs/remotes/origin/main", "HEAD")

    def run_gate(self, *args, expected=0, event=None):
        result = subprocess.run([GATE, *args], input=json.dumps(event or {}), capture_output=True, text=True, timeout=60,
                                env=os.environ | {"XDG_CACHE_HOME": str(self.root / ".cache")}, cwd=self.root)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result

    def finish(self, expected=0):
        event = {"hook_event_name": "Stop", "cwd": str(self.root), "session_id": "s-1"}
        return self.run_gate("hook", expected=expected, event=event).stderr

    def test_work_that_keeps_to_the_architecture_passes(self):
        self.write("adapters/files.py", "from core.tax import taxed\n\n\ndef twice(amount: int) -> int:\n    return taxed(amount) - 1\n")
        self.finish()

    def test_a_forbidden_dependency_sends_the_agent_back(self):
        self.write("core/tax.py", REACHES_OUT)
        output = self.finish(expected=2)
        self.assertIn("C2.undeclared core/tax.py", output)
        self.assertIn("component edge core -> adapters, which `edges` in architecture.yaml does not allow", output)
        self.assertNotIn("declare it in the record", output)

    def test_a_forbidden_dependency_that_was_there_before_does_not(self):
        self.write("core/tax.py", REACHES_OUT)
        self.base()
        self.write("core/tax.py", REACHES_OUT.replace("+ amount", "- amount"))
        self.finish()

    def test_a_file_outside_the_layout_and_the_components_is_named_once(self):
        self.write("helpers/text.py", "class Text:\n    name = 'a'\n\n\nclass Other:\n    name = 'b'\n")
        output = self.finish(expected=2)
        self.assertEqual(1, output.count("block STRUCTURE.unexpected helpers/text.py"))
        self.assertEqual(1, output.count("block C2.unmapped helpers/text.py"))

    def test_the_layout_also_covers_files_in_no_language(self):
        self.write("notes.txt", "todo\n")
        self.assertIn("STRUCTURE.unexpected notes.txt", self.finish(expected=2))

    def test_a_missing_part_is_named_and_can_be_a_conflict(self):
        self.write("architecture.yaml", ARCHITECTURE + LAYOUT.replace("core/]", "core/, web/]"))
        self.base()
        self.finish()
        self.write("app.py", APP.replace("+ 1", "- 1"))
        self.assertIn("STRUCTURE.missing web/", self.finish(expected=2))
        self.run_gate("conflict", "There is no web part yet", "--rule", "STRUCTURE.missing", "--file", "web/", expected=3)
        self.finish()

    def test_a_misplaced_file_can_be_a_conflict(self):
        self.write("helpers/text.py", TAX.replace("taxed", "doubled").replace("+ amount", "+ 1"))
        self.finish(expected=2)
        for rule in ("STRUCTURE.unexpected", "C2.unmapped"):
            self.run_gate("conflict", "It is a component of its own", "--rule", rule, "--file", "helpers/text.py", expected=3)
        self.finish()
        self.assertIn("no such built-in rule", self.run_gate("conflict", "x", "--rule", "C2.none", "--file", "app.py", expected=2).stderr)

    def test_old_misplaced_files_and_ignored_files_do_not_hold_the_agent_up(self):
        self.write("old.txt", "old\n")
        self.base()
        self.write(".gitignore", "build/\n")
        self.write("build/out.txt", "x\n")
        self.write("app.py", APP.replace("+ 1", "- 1"))
        self.finish()

    def test_a_declared_record_and_a_conflict_are_not_misplaced(self):
        self.write("changes/pay.yaml", "id: 'pay'\nreason: feature\nactor: Dana\nacceptance:\n  - It works\n")
        self.write("conflicts/a.yaml", "reason: x\n")
        self.finish()


if __name__ == "__main__":
    unittest.main()
