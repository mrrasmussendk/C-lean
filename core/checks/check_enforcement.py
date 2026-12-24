"""What the hooks enforce while an agent works: protected files, finishing, conflicts, scoped guidance and the log."""
import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
CLEAN = "def total(a: int, b: int) -> int:\n    return a + b\n"
FLAG = "def label(on: bool) -> str:\n    if on:\n        return 'on'\n    return 'off'\n"
MANY = "def many(a: int, b: int, c: int, d: int, e: int) -> int:\n    return a + b + c + d + e\n"
MODEL = """components:
  - {name: domain, paths: ["domain/**"]}
  - {name: store, paths: ["store/**"], effect: true}
edges:
  - {from: store, to: domain}
"""
RECORD = """id: 'pay'
reason: feature
actor: Dana
acceptance:
  - The invoice includes tax
delta:
  add: [{from: domain, to: store}]
"""


class EnforcementChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="enforcement-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name).resolve()
        self.write("app.py", CLEAN)
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.name", "Dana Developer")
        self.git("config", "user.email", "dana@example.invalid")
        self.run_gate("init", "--root", self.root)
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

    def configure(self, **hooks):
        path = self.root / "gate.yaml"
        config = yaml.safe_load(path.read_text())
        config["hooks"] = hooks
        path.write_text(yaml.safe_dump(config))

    def run_gate(self, *args, expected=0, event=None, variables=None):
        result = subprocess.run([GATE, *args], input=json.dumps(event or {}), capture_output=True, text=True, timeout=60,
                                env=os.environ | (variables or {}), cwd=self.root)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result

    def hook(self, name, expected=0, variables=None, **fields):
        event = {"hook_event_name": name, "cwd": str(self.root), "session_id": "s-1"} | fields
        return self.run_gate("hook", expected=expected, event=event, variables=variables)

    def before(self, file, tool="Edit", expected=0, **fields):
        path = {"file_path": str(self.root / file)}
        return self.hook("PreToolUse", expected=expected, tool_name=tool, tool_input=path, **fields)

    def log(self):
        return [json.loads(line) for line in (self.root / ".gate/log/checks.jsonl").read_text().splitlines()]

    # Protected files

    def test_an_edit_of_a_protected_file_is_refused_before_it_happens(self):
        for file in ("gate.yaml", "architecture.yaml", ".gate/baseline.yaml", ".github/workflows/x.yml", "CLAUDE.md",
                     ".claude/settings.json", "src/../gate.yaml", "changes/notes.md"):
            with self.subTest(file=file):
                self.assertIn("is protected", self.before(file, expected=2).stderr)

    def test_reading_and_ordinary_edits_are_not_refused(self):
        self.before("gate.yaml", tool="Read")
        self.before("app.py")
        self.before("new/file.py", tool="Write")
        self.hook("PreToolUse", tool_name="Edit", tool_input={"file_path": "/elsewhere/gate.yaml"})
        self.hook("PreToolUse", tool_name="Bash", tool_input={"command": "ls"})

    def test_a_relative_path_counts_from_where_the_agent_is(self):
        (self.root / "src").mkdir()
        event = {"cwd": str(self.root / "src"), "tool_name": "Write", "tool_input": {"file_path": "../gate.yaml"}}
        self.hook("PreToolUse", expected=2, **event)

    def test_the_agent_may_write_its_own_change_record_only(self):
        self.write("changes/old.yaml", RECORD)
        self.base()
        self.before("changes/old.yaml", expected=2)
        self.before("changes/new.yaml", tool="Write")
        self.write("changes/new.yaml", RECORD)
        self.git("add", ".")
        self.git("commit", "-qm", "Propose")
        self.before("changes/new.yaml")

    def test_a_broken_configuration_does_not_hold_the_agent_up(self):
        self.write("gate.yaml", "languages: [")
        self.before("app.py", expected=1)
        self.hook("Stop", expected=1)

    # Finishing

    def test_an_agent_that_changes_nothing_is_let_go_after_three_tries(self):
        self.write("flags.py", FLAG)
        self.assertIn("finish attempt 1 of 5", self.hook("Stop", expected=2).stderr)
        self.assertIn("finish attempt 2 of 5", self.hook("Stop", expected=2, stop_hook_active=True).stderr)
        notice = json.loads(self.hook("Stop", stop_hook_active=True).stdout)
        self.assertIn("1 findings left", notice["systemMessage"])
        self.assertEqual([False, False, True], [run["released"] for run in self.log()])

    def test_an_agent_that_makes_progress_is_held_up_to_the_limit(self):
        self.configure(finish_attempts=3)
        for attempt in range(1, 4):
            self.write(f"flags{attempt}.py", FLAG)
            self.hook("Stop", expected=2, stop_hook_active=attempt > 1)
        self.write("flags4.py", FLAG)
        self.hook("Stop", stop_hook_active=True)
        self.assertEqual([1, 2, 3, 4], [run["attempt"] for run in self.log()])

    def test_a_new_request_starts_counting_again(self):
        self.write("flags.py", FLAG)
        for active in (False, True):
            self.hook("Stop", expected=2, stop_hook_active=active)
        self.assertIn("attempt 1", self.hook("Stop", expected=2, stop_hook_active=False).stderr)

    def test_sessions_do_not_share_their_count(self):
        self.write("flags.py", FLAG)
        self.hook("Stop", expected=2)
        self.hook("Stop", expected=2, stop_hook_active=True)
        self.assertIn("attempt 1", self.hook("Stop", expected=2, stop_hook_active=True, session_id="../../s-2").stderr)
        self.assertFalse((self.root / ".gate/s-2").exists())

    def test_zero_attempts_never_holds_the_agent_up(self):
        self.configure(finish_attempts=0)
        self.write("flags.py", FLAG)
        self.assertIn("systemMessage", self.hook("Stop").stdout)

    def test_a_damaged_state_file_is_a_fresh_start(self):
        self.write("flags.py", FLAG)
        self.write(".gate/edit/sessions/s-1/finish", "?")
        self.assertIn("attempt 1", self.hook("Stop", expected=2, stop_hook_active=True).stderr)

    def test_a_wrong_hooks_setting_is_named(self):
        for hooks, reason in (({"finish_attempts": -1}, "finish_attempts must be"), ({"guidance": "some"}, "guidance must be full or scoped")):
            with self.subTest(hooks=hooks):
                self.configure(**hooks)
                self.assertIn(reason, self.run_gate("check", "--file", "app.py", expected=2).stderr)

    # Conflicts

    def test_a_conflict_excuses_only_its_rule_in_its_file(self):
        self.write("flags.py", FLAG + "\n\n" + MANY)
        self.write("other.py", FLAG)
        self.run_gate("conflict", "the framework's \\w \"signature\"", "--rule", "AR01", "--file", "flags.py", expected=3)
        output = self.hook("Stop", expected=2).stderr
        self.assertIn("report AR01 flags.py", output)
        self.assertIn("block SZ04 flags.py", output)
        self.assertIn("block AR01 other.py", output)
        self.write("other.py", CLEAN)
        self.write("flags.py", FLAG)
        self.hook("Stop")

    def test_a_conflict_without_a_scope_or_that_cannot_be_read_excuses_nothing(self):
        self.write("flags.py", FLAG)
        self.run_gate("conflict", "the whole task", expected=3)
        self.write("conflicts/broken.yaml", "rule: [AR01\n")
        self.hook("Stop", expected=2)

    def test_a_conflict_already_on_the_target_branch_excuses_nothing(self):
        self.run_gate("conflict", "old", "--rule", "AR01", "--file", "app.py", expected=3)
        self.base()
        self.write("app.py", FLAG)
        self.hook("Stop", expected=2)

    def test_conflicts_filed_in_the_same_second_are_all_kept(self):
        self.write("flags.py", FLAG)
        for rule in ("AR01", "SZ01", "SZ02"):
            self.run_gate("conflict", "why", "--rule", rule, "--file", "flags.py", expected=3)
        filed = [yaml.safe_load(path.read_text())["rule"] for path in (self.root / "conflicts").iterdir()]
        self.assertEqual(["AR01", "SZ01", "SZ02"], sorted(filed))

    def test_a_conflict_needs_a_rule_and_a_file_that_exist(self):
        for scope, reason in ((["--rule", "AR01"], "go together"), (["--file", "app.py"], "go together"),
                              (["--rule", "AR99", "--file", "app.py"], "no such built-in rule"), (["--rule", "AR01", "--file", "no.py"], "no such file")):
            with self.subTest(scope=scope):
                self.assertIn(reason, self.run_gate("conflict", "why", *scope, expected=2).stderr)

    # Scoped guidance

    def scoped(self):
        self.write("architecture.yaml", MODEL)
        self.configure(guidance="scoped")
        self.base()
        self.write("changes/pay.yaml", RECORD)

    def told(self, result):
        return json.loads(result.stdout)["hookSpecificOutput"]["additionalContext"] if result.stdout else ""

    def test_guidance_comes_once_per_component_and_again_after_compaction(self):
        self.scoped()
        first = self.told(self.before("domain/price.py", tool="Read"))
        for text in ("component `domain`", "It may depend on: none. Used by: store.", "The invoice includes tax", "domain -> store"):
            self.assertIn(text, first)
        self.assertEqual("", self.told(self.before("domain/tax.py", tool="Read")))
        second = self.told(self.before("store/db.py"))
        self.assertIn("component `store`", second)
        self.assertNotIn("invoice", second)
        self.assertIn("component `domain`", self.told(self.before("domain/price.py", tool="Read", agent_id="sub")))
        self.assertIn("invoice", self.told(self.hook("SessionStart", source="compact")))
        self.assertIn("component `domain`", self.told(self.before("domain/price.py", tool="Read")))

    def test_full_guidance_stays_quiet_in_the_hooks(self):
        self.assertEqual("", self.before("app.py", tool="Read").stdout)
        self.assertEqual("", self.hook("SessionStart", source="compact").stdout)

    def test_scoped_guidance_leaves_the_model_out_of_claude_md_only(self):
        self.scoped()
        self.run_gate("instructions")
        self.assertNotIn("Allowed edges:", (self.root / "CLAUDE.md").read_text())
        self.assertIn("| SZ01 |", (self.root / "CLAUDE.md").read_text())
        self.assertIn("Allowed edges: store -> domain", (self.root / "AGENTS.md").read_text())

    def test_the_rules_are_told_as_instructions_with_the_limits_of_the_repository(self):
        policy = self.root / "gate.yaml"
        policy.write_text(yaml.safe_dump({**yaml.safe_load(policy.read_text()), "rules": {"SZ04": {"limit": 7}}}))
        self.run_gate("instructions")
        told = (self.root / "CLAUDE.md").read_text()
        self.assertIn("| SZ04 | Give a function at most 7 parameters.", told)
        self.assertNotIn("{limit}", told)

    # Output for programs, and the log

    def test_json_says_what_is_wrong_and_how_to_fix_it(self):
        schema = json.loads((REPOSITORY / "spec/schemas/check-result.schema.json").read_text())
        self.write("flags.py", FLAG)
        self.git("add", ".")
        self.git("commit", "-qm", "Flag")
        for args in (["--file", "flags.py"], ["--stage", "rules"]):
            with self.subTest(args=args):
                result = json.loads(self.run_gate("check", "--json", *args, expected=1).stdout)
                self.assertEqual(set(schema["required"]), set(result))
                self.assertEqual(1, result["exit"])
                found = next(finding for finding in result["findings"] if finding["rule"] == "AR01")
                self.assertEqual(set(schema["properties"]["findings"]["items"]["required"]), set(found))
                self.assertEqual(("flags.py", 1, "block", True), (found["file"], found["line"], found["severity"], found["stops"]))
                self.assertIn("one function per branch", found["fix"])

    def test_json_reports_a_failure_of_the_gate_itself(self):
        for args in (["--stage", "nonsense"], ["--base", "no-such-ref"]):
            with self.subTest(args=args):
                result = json.loads(self.run_gate("check", "--json", *args, expected=2).stdout)
                self.assertEqual((2, []), (result["exit"], result["findings"]))
                self.assertTrue(result["error"])

    def test_the_log_says_who_ran_the_check(self):
        self.write("flags.py", FLAG)
        edit = {"tool_input": {"file_path": str(self.root / "flags.py")}, "model": "model-a"}
        self.hook("PostToolUse", expected=2, **edit)
        self.hook("PostToolUse", expected=2, **edit)
        named = {"GATE_SESSION": "run-7", "GATE_MODEL": "model-b", "GATE_AGENT": "bench", "GATE_ATTEMPT": "4"}
        self.run_gate("check", "--file", "flags.py", expected=1, variables=named)
        first, second, runner = self.log()
        self.assertEqual(("s-1", "claude-code", "model-a", 1), (first["session"], first["agent"], first["model"], first["attempt"]))
        self.assertEqual(2, second["attempt"])
        self.assertEqual(("run-7", "bench", "model-b", 4), (runner["session"], runner["agent"], runner["model"], runner["attempt"]))
        self.assertRegex(runner["version"], r"^\d+\.\d+\.\d+$")

    def test_stats_reads_old_and_new_lines(self):
        old = {"at": "x", "mode": "file", "change": "main", "seconds": 1, "exit": 1, "findings": {"AR01": 1}}
        self.write(".gate/log/checks.jsonl", json.dumps(old) + "\n")
        self.write("flags.py", FLAG)
        for active in (False, True, True):
            self.hook("Stop", expected=0 if len(self.log()) == 3 else 2, stop_hook_active=active)
        output = self.run_gate("stats").stdout
        self.assertIn("per-file checks: 1", output)
        self.assertRegex(output, r"finish checks: 3, .*let go with findings 1")

    # OpenCode

    def plugin(self, script):
        (self.root / "bin").mkdir(exist_ok=True)
        self.write("run.mjs", 'import plugin from "./.opencode/plugins/c-lean.js"\nconst directory = process.cwd()\n' + script)
        self.write("bin/c-lean", f'#!/bin/sh\nexec "{GATE}" "$@"\n')
        (self.root / "bin/c-lean").chmod(0o755)
        path = f"{self.root / 'bin'}{os.pathsep}{os.environ['PATH']}"
        result = subprocess.run(["node", "run.mjs"], cwd=self.root, capture_output=True, text=True, timeout=60, env=os.environ | {"PATH": path})
        self.assertEqual(0, result.returncode, result.stderr)
        return result.stdout

    REPORT = """
const attempt = async (name, run) => { try { await run(); console.log(name, "allowed") } catch (error) { console.log(name, "refused", error.message.includes("is protected")) } }
"""

    def test_opencode_1_refuses_protected_files_and_returns_findings(self):
        self.write("flags.py", FLAG)
        output = self.plugin(self.REPORT + """
const hooks = await plugin.server({ directory })
const before = (tool, args) => hooks["tool.execute.before"]({ tool, sessionID: "o", callID: "1" }, { args })
await attempt("config", () => before("edit", { filePath: "gate.yaml" }))
await attempt("source", () => before("write", { filePath: "app.py" }))
await attempt("patch", () => before("apply_patch", { patchText: "*** Begin Patch\\n*** Delete File: architecture.yaml\\n*** End Patch" }))
const output = { output: "done" }
await hooks["tool.execute.after"]({ tool: "edit", sessionID: "o", callID: "1", args: { filePath: "flags.py" } }, output)
console.log(output.output)
""")
        for line in ("config refused true", "source allowed", "patch refused true", "AR01 flags.py"):
            self.assertIn(line, output)
        self.assertEqual("opencode", self.log()[-1]["agent"])

    # The stand-in for OpenCode's client: a session whose messages the test sets, and a record of what the plugin sends.
    SESSION = """
const text = (value) => [{ type: "text", text: value }]
const user = (value) => ({ info: { role: "user", agent: "build", model: { providerID: "p", modelID: "m" } }, parts: text(value) })
const assistant = (info = { finish: "stop" }) => ({ info: { role: "assistant", ...info }, parts: text("Done.") })
let messages = [user("Do it."), assistant()], parentID
const client = {
  session: {
    get: async () => ({ data: { parentID } }), messages: async () => ({ data: messages }),
    promptAsync: async ({ path, body }) => {
      console.log("sent", path.id, body.agent, body.model.modelID, body.parts[0].text)
      messages.push(user(body.parts[0].text), assistant())
    },
  },
  tui: { showToast: async ({ body }) => console.log("toast", body.message) },
}
const hooks = await plugin.server({ directory, client })
const idle = async (name) => { console.log(name); await hooks.event({ event: { type: "session.idle", properties: { sessionID: "o" } } }) }
"""

    def test_opencode_1_sends_the_agent_back_when_it_finishes(self):
        self.write("shell.py", FLAG)
        output = self.plugin(self.SESSION + """
for (const turn of ["one", "two", "three"]) await idle(turn)
messages.push(user("And now this."), assistant())
await idle("new task")
""")
        one, two, three, new = (output.split(f"{turn}\n", 1)[1].split("\n" + after)[0] for turn, after in (("one", "two\n"), ("two", "three\n"), ("three", "new task\n"), ("new task", "never")))
        self.assertIn("sent o build m c-lean: files changed on this branch", one)
        self.assertIn("AR01 shell.py", one)
        self.assertIn("finish attempt 1 of 5", one)
        self.assertIn("finish attempt 2 of 5", two)
        self.assertIn("toast c-lean: the agent finished with 1 findings left", three)
        self.assertNotIn("sent", three)
        self.assertIn("finish attempt 1 of 5", new)
        self.assertEqual("opencode", self.log()[-1]["agent"])

    def test_opencode_1_leaves_an_agent_alone_that_did_not_finish_or_is_clean(self):
        self.write("more.py", CLEAN)
        output = self.plugin(self.SESSION + 'await idle("clean")')
        self.assertNotIn("sent", output)
        self.assertEqual("finish", self.log()[-1]["mode"])
        checks = len(self.log())
        self.write("shell.py", FLAG)
        output = self.plugin(self.SESSION + """
for (const info of [{ error: { name: "MessageAbortedError" } }, {}, { finish: "tool-calls" }]) {
  messages = [user("Do it."), assistant(info)]
  await idle("stopped by the user")
}
messages = [user("Do it.")]
await idle("not answered")
messages = [user("Do it."), assistant()]
parentID = "main"
await idle("subagent")
""")
        self.assertNotIn("sent", output)
        self.assertEqual(checks, len(self.log()))

    def test_opencode_2_refuses_protected_files_and_returns_findings(self):
        self.write("flags.py", FLAG)
        output = self.plugin(self.REPORT + """
const hooks = {}
await plugin.setup({ location: { directory }, tool: { hook: async (name, run) => { hooks[name] = run } } })
await attempt("config", () => hooks["execute.before"]({ tool: "edit", sessionID: "o", input: { path: "gate.yaml" } }))
const event = { tool: "write", sessionID: "o", status: "completed", input: { path: "flags.py" }, result: { content: "done" } }
await hooks["execute.after"](event)
console.log(JSON.stringify(event.result))
""")
        self.assertIn("config refused true", output)
        self.assertIn("AR01 flags.py", output)


if __name__ == "__main__":
    unittest.main()
