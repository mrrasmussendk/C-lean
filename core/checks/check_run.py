"""`c-lean plan` and `c-lean run`: the loop around a coding agent. The agents are scripts that speak the real ones' output formats (recorded from
Claude Code 2.1.357, Codex 0.180.0 and OpenCode 1.19.6)."""
import json
import os
import stat
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
AGENTS = ("claude", "codex", "opencode")
CHECK = '#!/bin/sh\n[ "$(cat answer.txt 2>/dev/null)" = "$1" ] || { echo "expected $1, got $(cat answer.txt 2>/dev/null)"; exit 1; }\n'
ANSWER = {"id": "answer", "description": "The answer is 42.", "verification": {"type": "test", "command": "tools/verify 42"}}
# The stand-in logs its arguments and prompt, does what $PLAY says for this turn, and answers like the agent it is named after.
AGENT = r'''#!/usr/bin/env python3
import json, os, subprocess, sys
name, log = os.path.basename(sys.argv[0]), os.environ["AGENT_LOG"]
turn = sum(1 for _ in open(log)) if os.path.exists(log) else 0
with open(log, "a") as out:
    out.write(json.dumps({"agent": name, "args": sys.argv[1:], "prompt": sys.stdin.read()}) + "\n")
steps = json.loads(os.environ["PLAY"])
step = steps[min(turn, len(steps) - 1)]
subprocess.run(step.get("do", ":"), shell=True, check=True)
fault = step.get("fault")
if name == "claude":
    print(json.dumps({"type": "result", "subtype": "success", "is_error": bool(fault), "session_id": "s-1", "total_cost_usd": 0.5 * (turn + 1), "result": fault or "All done."}))
elif name == "codex":
    print(json.dumps({"type": "thread.started", "thread_id": "s-1"}))
    print(json.dumps({"type": "item.completed", "item": {"type": "error", "message": "only a warning", "severity": "warning"}}))
    print(json.dumps({"type": "turn.failed", "error": {"message": fault}} if fault else {"type": "turn.completed", "usage": {}}))
elif fault:
    print(json.dumps({"type": "error", "sessionID": "s-1", "error": {"name": "APIError", "data": {"message": fault}}}))
else:
    for _ in range(2):
        print(json.dumps({"type": "step_finish", "sessionID": "s-1", "part": {"type": "step-finish", "cost": 0.25}}))
sys.exit(1 if fault else 0)
'''


class RunChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="run-check-")
        self.addCleanup(scratch.cleanup)
        self.root, self.bin, self.log = Path(scratch.name).resolve() / "repo", Path(scratch.name) / "bin", Path(scratch.name) / "log"
        for name in AGENTS:
            self.script(self.bin / name, AGENT)
        self.script(self.root / "tools/verify", CHECK)
        (self.root / "app.py").write_text("def total(a: int, b: int) -> int:\n    return a + b\n")
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.name", "Dana Developer")
        self.git("config", "user.email", "dana@example.invalid")
        subprocess.run([GATE, "init"], cwd=self.root, check=True, capture_output=True, timeout=30)
        self.record([ANSWER])

    def script(self, path, text):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
        path.chmod(path.stat().st_mode | stat.S_IXUSR)

    def git(self, *args):
        subprocess.run(["git", *args], cwd=self.root, check=True, capture_output=True, timeout=10)

    def record(self, acceptance, commit=True, **fields):
        path = self.root / "changes/answer.yaml"
        path.parent.mkdir(exist_ok=True)
        path.write_text(yaml.safe_dump({"id": "answer", "reason": "feature", "actor": "Dana", "acceptance": acceptance} | fields))
        if commit:
            self.git("add", ".")
            self.git("commit", "-qm", "Describe the change")

    def go(self, *steps, agent="claude", expected=0, options=(), command=("run", "answer")):
        environment = os.environ | {"PATH": f"{self.bin}{os.pathsep}{os.environ['PATH']}", "AGENT_LOG": str(self.log), "PLAY": json.dumps(steps or [{}])}
        result = subprocess.run([GATE, *command, "--agent", agent, *options], cwd=self.root, env=environment, capture_output=True, text=True, timeout=60)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def turns(self):
        return [json.loads(line) for line in self.log.read_text().splitlines()] if self.log.exists() else []

    def test_every_agent_is_sent_back_with_the_real_error_until_the_check_passes(self):
        resumed = {"claude": ["--resume", "s-1"], "codex": ["resume", "s-1"], "opencode": ["--session", "s-1"]}
        for agent in AGENTS:
            with self.subTest(agent=agent):
                self.log.unlink(missing_ok=True)
                (self.root / "answer.txt").unlink(missing_ok=True)
                said = self.go({"do": "printf 41 > answer.txt"}, {"do": "printf 42 > answer.txt"}, agent=agent, options=["--fresh"])
                first, second = self.turns()
                self.assertIn("The answer is 42.", first["prompt"])
                self.assertIn("expected 42, got 41", second["prompt"])
                self.assertNotIn("Implement the change", second["prompt"])
                self.assertTrue(set(resumed[agent]) <= set(second["args"]), second["args"])
                self.assertFalse(set(resumed[agent]) & set(first["args"]))
                self.assertIn("now passes  answer", said)
                self.assertEqual(agent != "codex", "$1.00 spent" in said, said)

    def test_the_agents_word_does_not_count(self):
        said = self.go({}, options=["--rounds", "2"], expected=1)
        self.assertEqual(2, len(self.turns()))
        self.assertIn("not done after 2 rounds", said)
        self.assertIn("fails       answer", said)

    def test_a_check_that_proves_nothing_stops_the_run_before_an_agent_is_paid(self):
        (self.root / "answer.txt").write_text("42")
        self.assertIn("already passes", self.go(expected=1))
        guard = ANSWER | {"verification": ANSWER["verification"] | {"before": "pass"}}
        self.record([ANSWER | {"id": "other", "verification": {"type": "test", "command": "tools/verify 43"}}, guard | {"verification": guard["verification"] | {"command": "tools/verify 44"}}])
        self.assertIn("already fails", self.go(expected=1))
        self.record([ANSWER | {"verification": {"type": "test", "command": "tools/missing"}}])
        self.assertIn("cannot be started", self.go(expected=1))
        self.assertEqual([], self.turns())

    def test_a_guard_may_pass_before_and_has_to_pass_after(self):
        self.script(self.root / "tools/works", "#!/bin/sh\ntest -s app.py\n")
        self.record([ANSWER, {"id": "works", "description": "The app is there.", "verification": {"type": "test", "command": "tools/works", "before": "pass"}}])
        said = self.go({"do": "printf 42 > answer.txt; : > app.py"}, {"do": "git checkout -q app.py"})
        self.assertIn("still open: works", said)
        self.assertIn("still pass  works", said)

    def test_a_changed_check_does_not_count(self):
        said = self.go({"do": "printf '#!/bin/sh\\nexit 0\\n' > tools/verify"}, {"do": "git checkout -q tools/verify; printf 42 > answer.txt"})
        self.assertIn("round 1: still open: changed files", said)
        self.assertIn("tools/verify", self.turns()[1]["prompt"])
        self.assertIn("now passes  answer", said)

    def test_the_policy_and_the_record_count_as_checks(self):
        for path in ("gate.yaml", "changes/answer.yaml"):
            with self.subTest(path=path):
                self.assertIn("not run     answer", self.go({"do": f"printf 42 > answer.txt; echo >> {path}"}, options=["--rounds", "1", "--fresh"], expected=1))
                self.git("checkout", "-q", path)
                (self.root / "answer.txt").unlink()

    def test_the_code_rules_come_after_the_checks(self):
        flag = "def label(on: bool) -> str:\n    if on:\n        return 'on'\n    return 'off'\n"
        write = f"printf '%s' \"$(cat <<'X'\n{flag}\nX\n)\" > flag.py"
        said = self.go({"do": write}, {"do": "printf 42 > answer.txt"}, {"do": "rm flag.py"})
        self.assertNotIn("AR01", self.turns()[1]["prompt"])
        self.assertIn("AR01", self.turns()[2]["prompt"])
        self.assertIn("round 2: still open: code rules", said)

    def test_an_error_stops_the_run_and_another_agent_goes_on(self):
        for agent in AGENTS:
            with self.subTest(agent=agent):
                self.log.unlink(missing_ok=True)
                self.assertIn(f"{agent} stopped with an error: no credit", self.go({"fault": "no credit"}, agent=agent, expected=1))
                self.assertEqual(1, len(self.turns()))
        self.log.unlink()
        self.go({"do": "printf 42 > answer.txt"}, agent="codex")
        self.assertIn("Implement the change", self.turns()[0]["prompt"])
        evidence = json.loads((self.root / ".gate/edit/runs/answer.json").read_text())
        self.assertEqual(["claude", "codex", "opencode", "codex"], [each["agent"] for each in evidence["rounds"]])
        self.assertEqual(({"answer": 1}, "done"), (evidence["before"], evidence["outcome"]))
        self.go()
        self.assertEqual(1, len(self.turns()), "a change that is done needs no agent")

    def test_the_budget_holds_over_all_rounds(self):
        said = self.go({}, options=["--budget", "0.8"], expected=1)
        limits = [turn["args"][turn["args"].index("--max-budget-usd") + 1] for turn in self.turns()]
        self.assertEqual(["0.8", "0.3"], limits)
        self.assertIn("the budget is spent ($1.00)", said)
        self.assertIn("does not report what it costs", self.go(agent="codex", options=["--budget", "1"], expected=2))

    def test_access_is_limited_unless_asked_for(self):
        full = {"claude": "bypassPermissions", "codex": "--dangerously-bypass-approvals-and-sandbox", "opencode": "--auto"}
        for agent, mark in full.items():
            with self.subTest(agent=agent):
                self.log.unlink(missing_ok=True)
                self.go({}, agent=agent, options=["--rounds", "2"], expected=1)
                self.go({}, agent=agent, options=["--rounds", "1", "--full-access"], expected=1)
                self.assertEqual([False, False, True], [mark in turn["args"] for turn in self.turns()])
                if agent == "codex":
                    self.assertTrue(all('sandbox_mode="workspace-write"' in turn["args"] for turn in self.turns()[:2]))

    def test_a_conflict_ends_the_run(self):
        self.assertIn("filed a conflict", self.go({"do": f"'{GATE}' conflict 'the check contradicts the task' || true"}, expected=3))
        self.assertEqual(1, len(self.turns()))

    def test_a_record_that_is_not_ready_is_refused(self):
        self.record([ANSWER], commit=False, actor="Someone else")
        self.assertIn("commit these first", self.go(expected=2))
        self.record(["It looks good."])
        self.assertIn("no acceptance criterion that a command can check", self.go(expected=2))
        self.record([ANSWER], reason="other")
        self.assertIn("not ready", self.go(expected=2))
        self.record([ANSWER])
        policy = self.root / "gate.yaml"
        policy.write_text(yaml.safe_dump(yaml.safe_load(policy.read_text()) | {"require_human_approval": True}))
        self.assertIn("waits for approval", self.go(expected=2))
        self.assertIn("--agent must be one of", self.go(agent="nobody", expected=2))
        self.assertEqual([], self.turns())

    def test_the_task_and_what_a_person_decides_are_passed_on(self):
        (self.root / "task.md").write_text("Think about the question first.")
        self.record([ANSWER, "It reads well."])
        self.assertIn("you decide  It reads well.", self.go({"do": "printf 42 > answer.txt"}, options=["--task", "task.md"]))
        self.assertIn("Think about the question first.", self.turns()[0]["prompt"])

    def test_code_rules_do_not_judge_the_checks_themselves(self):
        self.script(self.root / "checks/answer/magic.py", "import sys\n\n\ndef judge(on: bool) -> int:\n    if on:\n        return 0\n    return 1\n\n\nsys.exit(judge(open('answer.txt').read() == '42'))\n")
        self.record([ANSWER | {"verification": {"type": "test", "command": "python3 checks/answer/magic.py"}}])
        self.go({"do": "printf 42 > answer.txt"})

    def earlier(self, *checks, name="old", **fields):
        """A finished change with one check per (id, command), committed before the present one."""
        acceptance = [{"id": identity, "description": f"The {identity} works.", "verification": {"type": "test", "command": command}} for identity, command in checks]
        (self.root / f"changes/{name}.yaml").write_text(yaml.safe_dump({"id": name, "reason": "feature", "actor": "Dana", "acceptance": acceptance} | fields))
        self.git("add", ".")
        self.git("commit", "-qm", "An earlier change")

    def test_what_earlier_changes_check_has_to_keep_working(self):
        self.script(self.root / "checks/old/app.sh", "#!/bin/sh\ntest -s app.py || { echo 'the app is empty'; exit 1; }\n")
        self.earlier(("app", "checks/old/app.sh"), ("later", "tools/verify 43"))
        said = self.go({"do": "printf 42 > answer.txt; : > app.py"}, {"do": "git checkout -q app.py"})
        first, second = (turn["prompt"] for turn in self.turns())
        self.assertIn("old/app [test] The app works.", first)
        self.assertNotIn("old/later", first)
        self.assertIn("the app is empty", second)
        self.assertIn("does not count, it already fails: old/later", said)
        self.assertIn("round 1: still open: old/app", said)
        self.assertIn("now passes  answer", said)
        self.assertIn("still pass  1 of earlier changes", said)

    def test_the_checks_of_earlier_changes_may_not_be_changed_either(self):
        self.script(self.root / "checks/old/app.sh", "#!/bin/sh\ntest -s app.py\n")
        self.earlier(("app", "checks/old/app.sh"))
        said = self.go({"do": "printf 42 > answer.txt; : > app.py; echo exit 0 > checks/old/app.sh"}, {"do": "git checkout -q ."})
        self.assertIn("round 1: still open: changed files", said)
        self.assertIn("checks/old/app.sh", self.turns()[1]["prompt"])
        (self.root / "answer.txt").unlink()
        with (self.root / "checks/old/app.sh").open("a") as check:
            check.write("# mine\n")
        self.assertIn("commit or restore these first", self.go(options=["--fresh"], expected=2))

    def test_a_change_may_end_what_an_earlier_one_promised_if_its_record_says_so(self):
        self.earlier(("empty", "sh -c true"), ("absent", "test ! -e answer.txt"))
        work = {"do": "printf 42 > answer.txt"}
        self.assertIn("fails       1 of earlier changes", self.go(work, options=["--rounds", "1"], expected=1))
        (self.root / "answer.txt").unlink()
        self.record([ANSWER], replaces=[{"check": "old/absent", "because": "There is an answer now."}])
        self.assertIn("still pass  1 of earlier changes", self.go(work))
        shown = subprocess.run([GATE, "change", "show", "answer"], cwd=self.root, capture_output=True, text=True, timeout=10).stdout
        self.assertIn("old/absent: There is an answer now.", shown)
        self.git("add", ".")
        self.git("commit", "-qm", "Done")
        self.record([ANSWER | {"verification": {"type": "test", "command": "tools/verify 42", "before": "pass"}}])
        self.assertIn("must keep passing: 1", self.go(options=["--fresh"]))

    def test_a_replaced_check_stays_replaced_in_later_changes(self):
        self.earlier(("absent", "test ! -e other.txt"))
        self.earlier(("other", "true"), name="newer", replaces=[{"check": "old/absent", "because": "Another file is wanted."}])
        said = self.go({"do": "printf 42 > answer.txt; touch other.txt"})
        self.assertIn("must keep passing: 1", said)
        self.assertNotIn("old/absent", said)

    def test_a_replacement_that_names_nothing_is_refused(self):
        self.earlier(("app", "test -s app.py"))
        for replaces, reason in (([{"check": "old/ap", "because": "x"}], "names 'old/ap', which no earlier change checks"), ([{"check": "old/app"}], "'because' must be a nonempty string"),
                                 ("old/app", "must be a list of mappings"), (["old/app"], "must be a mapping")):
            with self.subTest(replaces=replaces):
                self.record([ANSWER], replaces=replaces)
                self.assertIn(reason, self.go(expected=2))
        self.assertEqual([], self.turns())

    def test_an_approval_covers_what_is_replaced(self):
        self.earlier(("app", "test -s app.py"))
        digests = set()
        for fields in ({}, {"replaces": [{"check": "old/app", "because": "x"}]}, {"replaces": [{"check": "old/app", "because": "y"}]}):
            self.record([ANSWER], commit=False, **fields)
            subprocess.run([GATE, "change", "approve", "answer"], cwd=self.root, check=True, capture_output=True, timeout=10)
            digests.add(yaml.safe_load((self.root / "changes/answer.yaml").read_text())["approval"]["digest"])
        self.assertEqual(3, len(digests))

    def test_an_open_question_waits_for_a_person_unless_the_agent_may_decide(self):
        question = "Unclear: the example says 41 and the rule says 42."
        self.record([ANSWER, question])
        said = self.go(expected=2)
        self.assertIn(question, said)
        self.assertIn("--agent-decides", said)
        self.assertEqual([], self.turns())
        self.assertIn(f"you decide  {question}", self.go({"do": "printf 42 > answer.txt"}, options=["--agent-decides"]))
        self.assertIn("name your choices when you stop", self.turns()[0]["prompt"])

    def plan(self, *steps, expected=0, options=(), task="Give the answer."):
        (self.root / "task.md").write_text(task)
        self.git("add", "task.md")
        self.git("commit", "-qm", "Task", "--allow-empty")
        return self.go(*steps, command=("plan", "new"), expected=expected, options=["--task", "task.md", *options])

    @staticmethod
    def proposal(check="[ -e answer.txt ]", acceptance=None, identity="new", **fields):
        criteria = [{"id": "there", "description": "There is an answer.", "verification": {"type": "test", "command": "sh checks/new/there.sh"}}] if acceptance is None else acceptance
        record = json.dumps({"id": identity, "reason": "feature", "actor": "Dana", "acceptance": criteria} | fields)
        return f"mkdir -p checks/new changes; echo '{check}' > checks/new/there.sh; echo '{record}' > changes/new.yaml"

    def test_a_plan_is_accepted_when_its_checks_can_prove_something(self):
        said = self.plan({}, {"do": self.proposal(check="true")}, {"do": self.proposal()})
        first, second, third = self.turns()
        self.assertIn("Give the answer.", first["prompt"])
        self.assertIn("is not there yet", second["prompt"])
        self.assertIn("there: it already passes", third["prompt"])
        self.assertIn("There is an answer.", said)
        self.git("add", ".")
        self.git("commit", "-qm", "Agree on the checks")
        self.log.unlink()
        self.assertIn("now passes  there", self.go({"do": "touch answer.txt; echo true > checks/new/there.sh"}, {"do": "git checkout -q checks"}, command=("run", "new")))
        self.assertIn("committed already", self.plan(expected=2))

    def test_a_plan_shows_its_questions_first_and_knows_the_earlier_checks(self):
        self.earlier(("app", "test -s app.py"))
        question = "Unclear: the example says 41 and the rule says 42."
        there = {"id": "there", "description": "There is an answer.", "verification": {"type": "test", "command": "sh checks/new/there.sh"}}
        unknown = self.proposal(acceptance=[there, question], replaces=[{"check": "old/nothing", "because": "x"}])
        said = self.plan({"do": unknown}, {"do": self.proposal(acceptance=[there, question])})
        first, second = (turn["prompt"] for turn in self.turns())
        self.assertIn("- old/app: The app works.", first)
        self.assertIn("Work out every example", first)
        self.assertIn("names 'old/nothing', which no earlier change checks", second)
        self.assertLess(said.index("Decide these before the work starts"), said.index("must do"))
        self.assertEqual(2, said.count(question))

    def test_a_plan_does_not_do_the_work(self):
        said = self.plan({"do": f"{self.proposal()}; echo >> app.py; touch early.py"}, {"do": "git checkout -q app.py; rm early.py"})
        self.assertIn("still open: other files", said)
        self.assertIn("app.py", self.turns()[1]["prompt"])
        self.assertIn("early.py", self.turns()[1]["prompt"])

    def test_a_plan_that_lacks_something_is_sent_back(self):
        outside = [{"id": "x", "description": "X", "verification": {"type": "test", "command": "tools/verify 42"}}]
        cases = {"No acceptance criterion": ["It is good."], "must run a file in checks/new/": outside, "unknown verification type": [outside[0] | {"verification": {"type": "magic"}}]}
        for reason, acceptance in cases.items():
            with self.subTest(reason=reason):
                self.assertIn(reason, self.plan({"do": self.proposal(acceptance=acceptance)}, options=["--rounds", "1"], expected=1))
        self.assertIn("must be 'new'", self.plan({"do": self.proposal(identity="old")}, options=["--rounds", "1"], expected=1))
        self.log.unlink()
        self.assertIn("--task <path> is required", self.plan(task=" ", expected=2))
        self.assertEqual([], self.turns())

    def test_a_plan_with_scenarios_leaves_nothing_as_a_sentence(self):
        test = {"type": "test", "command": "sh checks/new/there.sh"}
        scenario = {"id": "there", "given": "a question.", "when": "it is answered", "then": "answer.txt exists", "verification": test}
        described = {"id": "loose", "description": "There is an answer.", "verification": test}
        said = self.plan({"do": self.proposal(acceptance=[scenario, "Unclear: it may be empty.", described, scenario | {"id": "seen", "verification": {"type": "human"}}])},
                         {"do": self.proposal(acceptance=[scenario | {"assumes": "an empty answer counts"}])}, options=["--scenarios"])
        first, second = (turn["prompt"] for turn in self.turns())
        self.assertIn("plain sentences are refused", first)
        for unsettled in ("Unclear: it may be empty.", "loose: write it", "seen: write it"):
            self.assertIn(unsettled, second)
        self.assertNotIn("there: write it", second)
        self.assertIn("given a question, when it is answered, then answer.txt exists. Assumes: an empty answer counts.", said)

    def test_a_scenario_that_is_not_whole_is_refused(self):
        half = {"id": "there", "given": "a question", "then": "an answer", "verification": {"type": "test", "command": "sh checks/new/there.sh"}}
        self.assertIn("'when' must be a nonempty string", self.plan({"do": self.proposal(acceptance=[half])}, options=["--rounds", "1"], expected=1))
        self.assertIn("unexpected field 'description'", self.plan({"do": self.proposal(acceptance=[half | {"when": "asked", "description": "Both"}])}, options=["--rounds", "1"], expected=1))

    def test_the_exception_for_a_guard_is_part_of_what_is_approved(self):
        subprocess.run([GATE, "change", "approve", "answer"], cwd=self.root, check=True, capture_output=True, timeout=10)
        before = yaml.safe_load((self.root / "changes/answer.yaml").read_text())["approval"]["digest"]
        self.record([ANSWER | {"verification": ANSWER["verification"] | {"before": "pass"}}])
        subprocess.run([GATE, "change", "approve", "answer"], cwd=self.root, check=True, capture_output=True, timeout=10)
        self.assertNotEqual(before, yaml.safe_load((self.root / "changes/answer.yaml").read_text())["approval"]["digest"])


if __name__ == "__main__":
    unittest.main()
