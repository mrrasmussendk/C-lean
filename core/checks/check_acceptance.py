"""Approval, dispatch and verdicts for acceptance criteria on a saved C1 change."""

import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

import yaml

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
FIXTURE = REPOSITORY / "corpus/contract/c1-acceptance-criteria"
TEST = """- id: total
  description: Show the total
  verification:
    type: test
    command: tools/verify total
"""
HUMAN = """- id: display
  description: Check the layout
  verification: {type: human}
"""


class AcceptanceChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="gate-acceptance-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        shutil.copytree(FIXTURE, self.root, dirs_exist_ok=True)
        subprocess.run(["git", "init", "-q"], cwd=self.root, check=True)
        subprocess.run(["git", "config", "user.name", "marc"], cwd=self.root, check=True)
        self.path = self.root / "changes/c1.yaml"
        self.prefix = self.path.read_text().split("acceptance:")[0]
        self.marker = self.root / "ran"
        tool = self.root / "tools/verify"
        tool.parent.mkdir(exist_ok=True)
        tool.write_text("""#!/bin/sh
printf '%s\\n' "$@" >> ran
if [ "$1" = broken ]; then echo "wrong amount" >&2; exit 7; fi
""")
        tool.chmod(0o755)

    def invoke(self, expected, *args):
        result = subprocess.run([str(GATE), *args], cwd=self.root, capture_output=True, text=True, timeout=15)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def propose(self, criteria):
        self.path.write_text(self.prefix + "acceptance:\n" + criteria)

    def test_sentences_keep_the_legacy_digest(self):
        original = yaml.safe_load(self.path.read_text())["approval"]["digest"]
        self.assertIn("Enter repeats", self.invoke(0, "check", "--offline"))
        self.invoke(0, "change", "approve", "c1")
        self.assertEqual(original, yaml.safe_load(self.path.read_text())["approval"]["digest"])

    def test_reapproval_preserves_criteria_after_the_approval_block(self):
        approval = self.path.read_text().split("approval:\n")[1]
        self.path.write_text(self.prefix + "approval:\n" + approval + "\nacceptance:\n" + TEST + HUMAN)
        expected = yaml.safe_load(self.path.read_text())["acceptance"]
        self.invoke(0, "change", "approve", "c1")
        self.assertEqual(expected, yaml.safe_load(self.path.read_text())["acceptance"])
        self.assertIn("display [human]", self.invoke(0, "check", "--offline"))
        self.assertEqual(["total"], self.marker.read_text().splitlines())

    def test_offline_judge_mint_does_not_run_acceptance_commands(self):
        self.propose(TEST)
        self.invoke(0, "change", "approve", "c1")
        judge = self.root / "tools/judge"
        judge.write_text("#!/bin/sh\ncat >/dev/null\necho pass\n")
        judge.chmod(0o755)
        with (self.root / "gate.yaml").open("a") as config:
            config.write("\njudge: {command: [tools/judge], fail_history: history.yaml, votes: 1}\n")
        with patch.dict(os.environ, CI="true"):
            self.assertIn("minted", self.invoke(0, "judge", "mint", "--offline"))
        self.assertFalse(self.marker.exists())

    def test_review_before_approval_and_scope_of_execution(self):
        self.propose(TEST + HUMAN + "- Keep the receipt legible\n")
        for action in ("show", "approve"):
            output = self.invoke(0, "change", action, "c1")
            for value in ("total [test]", "Show the total", "tools/verify total", "display [human]", "Keep the receipt"):
                self.assertIn(value, output)
        self.invoke(0, "check", "--offline", "--stage", "tests")
        self.assertFalse(self.marker.exists())
        for scope in ((), ("--stage", "rules")):
            output = self.invoke(0, "check", "--offline", *scope)
            self.assertIn("passed (exit 0)", output)
            self.assertIn("display [human]", output)
            self.assertIn("Keep the receipt", output)
            self.assertEqual(["total"], self.marker.read_text().splitlines())
            self.marker.unlink()

    def test_nonzero_and_unavailable_commands_block_with_evidence(self):
        self.propose(TEST.replace("verify total", "verify broken") + TEST.replace("id: total", "id: absent").replace("verify", "missing"))
        self.invoke(0, "change", "approve", "c1")
        output = self.invoke(1, "check", "--offline")
        for value in ("block C1.acceptance", "total [test]", "exit 7", "wrong amount", "absent [test]", "tools/missing"):
            self.assertIn(value, output)

    def test_shell_metacharacters_stay_literal_arguments(self):
        self.propose(TEST.replace("verify total", "verify total && echo extra"))
        self.invoke(0, "change", "approve", "c1")
        self.invoke(0, "check", "--offline")
        self.assertEqual(["total", "&&", "echo", "extra"], self.marker.read_text().splitlines())

    def test_default_runs_valid_acceptance_tests_without_approval(self):
        self.propose(TEST)
        self.assertIn("passed (exit 0)", self.invoke(0, "check", "--offline"))
        self.assertEqual(["total"], self.marker.read_text().splitlines())

    def require_approval(self):
        with (self.root / "gate.yaml").open("a") as config:
            config.write("\nrequire_human_approval: true\n")

    def test_unapproved_or_implementer_authored_approval_never_runs(self):
        self.require_approval()
        self.propose(TEST)
        self.assertIn("C1.approval", self.invoke(1, "check", "--offline"))
        self.invoke(0, "change", "approve", "c1")
        approved = self.path.read_text()
        blank = yaml.safe_load(approved)
        blank["approval"]["approver"] = " "
        self.path.write_text(yaml.safe_dump(blank))
        self.assertIn("C1.approval", self.invoke(1, "check", "--offline"))
        self.path.write_text(approved)
        changes = self.root / ".gate/changeset.yaml"
        changes.write_text(changes.read_text().replace("author: marc", "author: agent-bot"))
        self.assertIn("C1.approval", self.invoke(1, "check", "--offline"))
        self.assertFalse(self.marker.exists())

    def test_verification_details_and_legacy_conversion_invalidate_approval(self):
        self.require_approval()
        self.propose(TEST + HUMAN)
        self.invoke(0, "change", "approve", "c1")
        original = self.path.read_text()
        for before, after in (
            ("id: total", "id: subtotal"), ("Show the total", "Show anything"),
            ("verify total", "verify other"), ("{type: human}", "{type: test, command: tools/verify other}"),
            (HUMAN, "- Check the layout\n"), (TEST + HUMAN, "- Show the total\n- Check the layout\n"),
        ):
            with self.subTest(after=after):
                self.path.write_text(original.replace(before, after))
                self.assertIn("C1.edited", self.invoke(1, "check", "--offline"))
                self.assertFalse(self.marker.exists())

    def test_invalid_criteria_cannot_be_approved_or_silently_ignored(self):
        for invalid in (
            TEST + TEST, TEST.replace("id: total", "id: ''"), TEST.replace("description:", "descrption:"),
            TEST.replace("verification:", "verificaton:"), TEST.replace("type: test", "type: unknown"),
            TEST.replace("type: test", "type: human"), TEST.replace("command:", "commands:"),
            TEST.replace("tools/verify total", "[tools/verify]"), TEST.replace("tools/verify total", "null"),
            TEST + "    timeout: 1\n", HUMAN.replace("{type: human}", "{}"), "- [nested]\n",
            "  id: total\n  description: Not a list\n",
        ):
            with self.subTest(invalid=invalid):
                self.propose(invalid)
                unchanged = self.path.read_text()
                self.assertIn("acceptance", self.invoke(2, "change", "approve", "c1"))
                self.assertEqual(unchanged, self.path.read_text())
                self.assertIn("acceptance", self.invoke(2, "check", "--offline"))
                self.assertFalse(self.marker.exists())


if __name__ == "__main__":
    unittest.main()
