"""Approval policy, generated instructions and change-record integrity through the CLI."""
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
FIXTURES = REPOSITORY / "corpus/contract"


class ApprovalChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="change-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        shutil.copytree(FIXTURES / "c1-proposal-awaits-approval", self.root, dirs_exist_ok=True)
        self.config = self.root / "gate.yaml"
        self.defaults = self.config.read_text().replace("require_human_approval: true\n", "")
        self.config.write_text(self.defaults)
        self.record = self.root / "changes/c1.yaml"

    def gate(self, *args, expected=0):
        result = subprocess.run([GATE, *args, "--root", self.root], capture_output=True, text=True, timeout=30)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.root, check=True, capture_output=True, timeout=10)

    def test_toggle_on_existing_repository(self):
        for setting, required in ((None, False), ("true", True), ("false", False)):
            with self.subTest(setting=setting):
                self.config.write_text(self.defaults + (f"require_human_approval: {setting}\n" if setting else ""))
                output = self.gate("check", "--offline", expected=int(required))
                self.assertEqual(required, "C1.approval" in output)
                for command in (("change", "show", "c1"), ("change", "list")):
                    output = self.gate(*command)
                    self.assertIn("waits for approval" if required else "approval optional", output)
                    self.assertEqual(required, "waits for approval" in output)
                self.gate("instructions")
                for name in ("CLAUDE.md", "AGENTS.md"):
                    text = (self.root / name).read_text()
                    self.assertEqual(1, text.count("<!-- gate:begin"))
                    self.assertEqual(required, "c-lean change approve" in text)
                message = self.gate("change", "new", f"new-{setting}")
                self.assertEqual(required, "c-lean change approve" in message)

    def test_off_does_not_require_fresh_approval_or_relax_record_fields(self):
        self.record.write_text(self.record.read_text() + "approval: {approver: agent-bot, digest: stale}\n")
        self.gate("check", "--offline")
        self.record.write_text("id: c1\nreason: [feature, fix]\nactor: '  '\n")
        output = self.gate("check", "--offline", expected=1)
        self.assertIn("C1.actor", output)
        self.assertIn("C1.reason", output)
        self.assertNotIn("C1.approval", output)

    def test_declaration_order_is_independent_of_path_protection(self):
        self.config.write_text(self.defaults.replace("- changes/**\n", ""))
        self.gate("check", "--offline")
        path = self.root / ".gate/changeset.yaml"
        change = yaml.safe_load(path.read_text())
        change["commits"].reverse()
        path.write_text(yaml.safe_dump(change))
        self.assertIn("C2.order", self.gate("check", "--offline", expected=1))

    def test_invalid_setting_stops_before_writing(self):
        for value in ("yes", "[]", "", "ture"):
            self.config.write_text(self.defaults + f"require_human_approval: {value}\n")
            self.assertIn("must be true or false", self.gate("change", "new", "test", expected=2))
            self.assertFalse((self.root / "changes/test.yaml").exists())

    def test_approval_preserves_fields_and_quotes_git_names(self):
        self.git("init", "-q")
        self.git("config", "user.name", "agent-bot")
        self.gate("change", "approve", "c1", expected=1)
        name = "Sam: O'Neil # QA"
        self.git("config", "user.name", name)
        self.config.write_text(self.defaults + "require_human_approval: true\n")
        self.record.write_text(self.record.read_text() + "approval:\n  approver: old\n  digest: stale\n"
                               "acceptance: [Preserve this criterion]\n")
        before = yaml.safe_load(self.record.read_text())
        for _ in range(2):
            self.gate("change", "approve", "c1")
            after = yaml.safe_load(self.record.read_text())
            self.assertEqual(name, after["approval"]["approver"])
            self.assertEqual(before | {"approval": after["approval"]}, after)
            self.assertIn(f"approved by {name}", self.gate("change", "show", "c1"))
        self.assertIn("C1.approval", self.gate("check", "--offline", expected=1))

    def test_required_approval_must_be_committed(self):
        self.config.write_text(self.defaults + "require_human_approval: true\n")
        self.git("init", "-q")
        self.git("config", "user.name", "Reviewer")
        self.git("config", "user.email", "reviewer@example.invalid")
        self.git("add", "gate.yaml", "architecture.yaml")
        self.git("commit", "-qm", "Base")
        self.git("branch", "baseline")
        self.git("add", "changes/c1.yaml")
        self.git("commit", "-qm", "Propose")
        self.gate("change", "approve", "c1")
        args = ("check", "--base", "baseline", "--stage", "rules")
        self.assertIn("C1.approval", self.gate(*args, expected=1))
        self.git("commit", "-qm", "Approve", "--", "changes/c1.yaml")
        self.gate(*args)

    def test_change_id_cannot_escape_records_directory(self):
        for command in ("new", "show", "approve"):
            self.gate("change", command, "../outside", expected=2)
        self.assertFalse((self.root / "outside.yaml").exists())

    def test_modify_permission_does_not_allow_deletion(self):
        shutil.copytree(FIXTURES / "hd03-test-deleted", self.root, dirs_exist_ok=True)
        self.record.write_text("id: c1\nactor: sam\nreason: fix\ntests:\n  modify: [{test: tests/test_orders.py}]\n")
        self.assertIn("HD03", self.gate("check", "--offline", expected=1))
        self.record.write_text(self.record.read_text().replace("modify:", "delete:"))
        self.gate("check", "--offline")

    def test_new_repository_and_existing_record_protection(self):
        self.config.unlink()
        (self.root / "app.py").write_text("value = 1\n")
        self.git("init", "-q")
        self.git("config", "user.name", "agent-bot")
        self.git("config", "user.email", "agent@example.invalid")
        self.gate("init")
        self.assertIs(False, yaml.safe_load(self.config.read_text())["require_human_approval"])
        self.assertNotIn("c-lean change approve", (self.root / "AGENTS.md").read_text())
        self.git("add", ".")
        self.git("commit", "-qm", "Base")
        self.record.write_text(self.record.read_text() + "acceptance: [New request]\n")
        self.git("commit", "-qam", "Edit an existing record")
        output = self.gate("check", "--base", "HEAD~1", "--stage", "rules", expected=1)
        self.assertIn("HD02", output)
        self.assertNotIn("C1.approval", output)


if __name__ == "__main__":
    unittest.main()
