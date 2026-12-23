"""Agent hooks: how init installs them, what they check, and whose commits count as the implementer's."""
import json
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
CLEAN = "def total(a: int, b: int) -> int:\n    return a + b\n"
FLAG = "def label(on: bool) -> str:\n    if on:\n        return 'on'\n    return 'off'\n"
SETTINGS = ".claude/settings.json"
CLAUDE = "Co-Authored-By: Claude <noreply@anthropic.com>"


class HookChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="hook-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name).resolve()
        self.write("app.py", CLEAN)
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.name", "Dana Developer")
        self.git("config", "user.email", "dana@example.invalid")

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.root, check=True, capture_output=True, timeout=10)

    def commit(self, *messages):
        self.git("add", ".")
        self.git("commit", "-qm", "\n\n".join(messages))

    def gate(self, *args, expected=0, event=None):
        call = [GATE, *args] if event is not None else [GATE, *args, "--root", self.root]
        result = subprocess.run(call, input=json.dumps(event or {}), capture_output=True, text=True, timeout=60)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def stop(self, expected=0, **fields):
        return self.gate("hook", expected=expected, event={"hook_event_name": "Stop", "cwd": str(self.root)} | fields)

    def settings(self):
        return json.loads((self.root / SETTINGS).read_text())

    def test_init_adds_hooks_to_existing_settings_and_keeps_the_rest(self):
        own = {"matcher": "Write", "hooks": [{"type": "command", "command": "fmt 'é' && lint"}]}
        self.write(SETTINGS, json.dumps({"permissions": {"allow": ["Bash(ls:*)"]}, "hooks": {"PostToolUse": [own]}}))
        self.assertIn(f"added the c-lean hooks to {SETTINGS}", self.gate("init"))
        merged = self.settings()
        self.assertEqual({"allow": ["Bash(ls:*)"]}, merged["permissions"])
        self.assertEqual(own, merged["hooks"]["PostToolUse"][0])
        self.assertIn("fmt 'é' && lint", (self.root / SETTINGS).read_text())
        for event in ("PreToolUse", "PostToolUse", "Stop", "SessionStart"):
            self.assertEqual("c-lean hook", merged["hooks"][event][-1]["hooks"][0]["command"])
        before = (self.root / SETTINGS).read_text()
        self.assertIn(f"kept {SETTINGS}", self.gate("init"))
        self.assertEqual(before, (self.root / SETTINGS).read_text())
        self.assertNotIn("note:", self.gate("doctor"))

    def test_init_warns_when_settings_cannot_be_merged(self):
        for text in ('{\n  // mine\n  "hooks": {}\n}\n', '{"hooks": []}', '{"hooks": {"Stop": {}}}', "[]", ""):
            with self.subTest(text=text):
                self.write(SETTINGS, text)
                self.assertIn("were NOT added", self.gate("init"))
                self.assertEqual(text, (self.root / SETTINGS).read_text())
                self.assertIn("lacks a c-lean hook", self.gate("doctor"))

    def test_doctor_names_unprotected_agent_files(self):
        self.gate("init")
        config = self.root / "gate.yaml"
        self.assertIn(SETTINGS, yaml.safe_load(config.read_text())["protected"])
        config.write_text(config.read_text().replace('  - "CLAUDE.md"\n', ""))
        output = self.gate("doctor")
        self.assertIn("CLAUDE.md", output)
        self.assertNotIn("AGENTS.md", output)

    def test_edit_event_checks_one_file_from_a_subdirectory(self):
        self.gate("init")
        self.write("src/flags.py", FLAG)
        self.write("other.py", FLAG)
        event = {"cwd": str(self.root / "src"), "tool_input": {"file_path": str(self.root / "src/flags.py")}}
        output = self.gate("hook", expected=2, event=event)
        self.assertIn("AR01 src/flags.py", output)
        self.assertNotIn("other.py", output)
        event["tool_input"]["file_path"] = str(self.root / "app.py")
        self.gate("hook", event=event)

    def test_a_missing_function_is_left_to_the_finish_check(self):
        self.gate("init")
        self.commit("Base")
        self.git("update-ref", "refs/remotes/origin/main", "HEAD")
        event = {"cwd": str(self.root), "tool_input": {"file_path": str(self.root / "app.py")}}
        self.write("app.py", "def total(a: int) -> int:\n    return later(a) + 1\n")
        self.assertNotIn("GR01", self.gate("hook", event=event))
        self.assertIn("GR01 app.py:2", self.gate("check", "--file", "app.py", expected=1))
        self.assertIn("GR01 app.py:2", self.stop(expected=2))
        self.write("app.py", "def total(a) -> int:\n    return a.sum()\n")
        self.assertIn("GR01 app.py:2", self.gate("hook", expected=2, event=event))

    def test_finishing_checks_files_however_they_were_written(self):
        self.gate("init")
        self.commit("Base")
        self.git("update-ref", "refs/remotes/origin/main", "HEAD")
        self.stop()
        self.write("untracked file.py", FLAG)
        self.assertIn("AR01 untracked file.py", self.stop(expected=2))
        self.commit("Commit it")
        self.assertIn("AR01 untracked file.py", self.stop(expected=2))
        self.write("untracked file.py", CLEAN)
        self.stop()

    def test_finishing_ignores_files_the_change_did_not_touch(self):
        self.gate("init")
        self.write("old.py", FLAG)
        self.commit("Base")
        self.write("app.py", CLEAN + "\n\n" + CLEAN.replace("total", "count"))
        self.assertNotIn("old.py", self.stop())

    def test_co_author_is_an_implementer(self):
        self.gate("init")
        self.commit("Base")
        for trailers, blocked in (("Signed-off-by: Dana <d@example.invalid>", False), (CLAUDE, True),
                                  (f"Co-authored-by: Sam <sam@example.invalid>\n{CLAUDE}", True)):
            with self.subTest(trailers=trailers):
                self.write("gate.yaml", (self.root / "gate.yaml").read_text() + "# edited\n")
                self.commit("Edit policy", trailers)
                output = self.gate("check", "--base", "HEAD~1", "--stage", "rules", expected=1)
                self.assertEqual(blocked, "HD02 gate.yaml" in output, output)


if __name__ == "__main__":
    unittest.main()
