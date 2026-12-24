"""
The c-lean-run arm: `c-lean plan` has Claude Code write checks from the task, then `c-lean run` has it do the work until they
hold. c-lean starts Claude Code through `turn.py`, which keeps the ledger and the transcript as in the other arms.
"""
import json
import os
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

import layers

KEPT = ".git/bench-checks"
ROUNDS = {"plan": 3, "run": 4}
TURNS = Path("/opt/bench/turns")
CONFLICT = 3


def restore(root):
    """Puts back the checks of the checkpoints before this one. They wait in .git, because the code that is handed in must not hold them."""
    if (root / KEPT).exists():
        shutil.copytree(root / KEPT, root, dirs_exist_ok=True)


class Loop:
    """One checkpoint. `turns` are the results of Claude Code so far, in the order they ran."""

    def __init__(self, root, arguments, allowance, environment):
        split = arguments.index("--")
        self.root, self.allowance = root, allowance
        self.id = f"task-{len(list((root / KEPT / 'changes').glob('*'))) + 1}"
        self.flags = [flag for flag in arguments[:split] if flag != "--print"]
        self.task = arguments[split + 1]
        self.scratch = Path(tempfile.mkdtemp(prefix="bench-loop-"))
        (self.scratch / "task.md").write_text(self.task)
        self.environment = environment | {"BENCH_FLAGS": json.dumps(self.flags), "BENCH_SCRATCH": str(self.scratch), "PATH": f"{TURNS}{os.pathsep}{environment['PATH']}"}

    def turns(self):
        path = self.scratch / "results.jsonl"
        return [json.loads(line) for line in path.read_text().splitlines()] if path.exists() else []

    def spent(self):
        return sum(turn["bench_usd"] for turn in self.turns())

    def failed(self):
        """Whether the last turn ended in an error of Claude Code or of the account: then nothing after it can work either."""
        return bool(self.turns()) and self.turns()[-1].get("is_error", False)

    def c_lean(self, command):
        """A limit on starting rounds only. A turn that has begun may use the money of the whole run, as in the other arms."""
        budget = max(self.allowance - self.spent(), 0.01)
        result = subprocess.run([layers.C_LEAN, command, self.id, "--agent", "claude", "--task", str(self.scratch / "task.md"), "--rounds", str(ROUNDS[command]),
                                 "--budget", f"{budget:.2f}", "--full-access", *(["--agent-decides"] if command == "run" else [])], cwd=self.root, env=self.environment, capture_output=True, text=True, check=False)
        return result.returncode, (result.stdout + result.stderr)[-4000:]

    def direct(self):
        """Without checks to go by, the task is done as in the prompt arm: bad checks must not cost the arm its answer."""
        subprocess.run(["claude", "-p"], input=self.task, cwd=self.root, env=self.environment, capture_output=True, text=True, check=False)

    def work(self):
        """What happened, for the report."""
        planned, plan = self.c_lean("plan")
        report = {"planned": planned == 0, "plan": plan, "proved": False, "run": "", "checks": self.checks()}
        if self.failed():
            return report
        if planned == 0:
            self.keep()
            for step in (["add", "-A"], ["commit", "-q", "--no-verify", "-m", "Checks for the task"]):
                subprocess.run(["git", *step], cwd=self.root, env=self.environment, check=True, capture_output=True)
            before = len(self.turns())
            code, report["run"] = self.c_lean("run")
            report |= {"proved": code == 0, "conflict": code == CONFLICT, "rounds": len(self.turns()) - before}
        if not self.failed() and (not report.get("rounds") or report["conflict"]):
            layers.remove_plan(self.root)
            self.direct()
        return report

    def keep(self):
        """For the checkpoints after this one. A check that still fails when they begin does not count there."""
        for name in (f"changes/{self.id}.yaml", f"checks/{self.id}"):
            target = self.root / KEPT / name
            target.parent.mkdir(parents=True, exist_ok=True)
            subprocess.run(["cp", "-r", str(self.root / name), str(target)], check=True)

    def checks(self):
        record = self.root / f"changes/{self.id}.yaml"
        return {"record": record.read_text(), "files": {path.name: path.read_text(errors="replace") for path in sorted((self.root / f"checks/{self.id}").rglob("*")) if path.is_file() and path.suffix != ".pyc"}} if record.exists() else {}

    def transcript(self):
        path = self.scratch / "stream.jsonl"
        return path.read_text() if path.exists() else ""

    def result(self):
        """One result line for the checkpoint, with everything it cost."""
        turns = self.turns()
        if not turns:
            return None
        usage = {name: sum(turn["bench_usage"].get(name) or 0 for turn in turns) for name in ("input_tokens", "output_tokens", "cache_creation_input_tokens", "cache_read_input_tokens")}
        last = {name: value for name, value in turns[-1].items() if not re.match("bench_", name)}
        return last | {"total_cost_usd": self.spent(), "usage": usage}
