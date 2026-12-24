"""
Stands in for `claude` in the benchmark's container. It puts the arm's layer into the workspace, runs Claude Code with the
money that is left, writes down what it cost, and takes the layer out again. Claude Code's own output passes through.
"""
import json
import os
import subprocess
import sys
from pathlib import Path

import layers
import loop

LEDGER = Path("/bench-ledger")
CENT = 0.01
IGNORED = [".venv/", "venv/", "__pycache__/", "*.pyc", "node_modules/", ".pytest_cache/", ".mypy_cache/", ".ruff_cache/"]
IDENTITY = {"NAME": "agent-bot", "EMAIL": "agent-bot@example.invalid"}


def environment():
    """Claude Code's environment, the same in every arm. The container's user has no name, and git asks for one."""
    names = {f"GIT_{role}_{key}": value for role in ("AUTHOR", "COMMITTER") for key, value in IDENTITY.items()}
    trust = {"GIT_CONFIG_COUNT": "1", "GIT_CONFIG_KEY_0": "safe.directory", "GIT_CONFIG_VALUE_0": "*"}
    return os.environ | names | trust | {"PATH": f"/opt/bench/bin{os.pathsep}{os.environ['PATH']}"}


def git(root, *args):
    subprocess.run(["git", *args], cwd=root, check=True, capture_output=True)


def start_repository(root):
    if not (root / ".git").exists():
        git(root, "init", "-q", "-b", "main")
    (root / ".git/info").mkdir(exist_ok=True)
    (root / ".git/info/exclude").write_text("\n".join(IGNORED) + "\n")


def commit_start(root):
    """Everything up to here is the base; what the agent does from here on is the change."""
    git(root, "add", "-A")
    git(root, "commit", "-q", "--allow-empty", "--no-verify", "-m", "Start of the checkpoint")
    git(root, "update-ref", "refs/remotes/origin/main", "HEAD")


class Ledger:
    """Money spent, on the host's disk. A call is written down with its limit before it starts, so one that dies counts in full."""

    def __init__(self, directory):
        self.path = directory / "spend.jsonl"
        self.launch = json.loads((directory / "launch.json").read_text())

    def left(self):
        calls = {}
        for line in self.path.read_text().splitlines() if self.path.exists() else []:
            entry = json.loads(line)
            if entry["launch"] == self.launch["id"]:
                calls[entry["call"]] = entry["usd"]
        return self.launch["usd"] - sum(calls.values())

    def allowance(self):
        """An equal share of what is left for each checkpoint that is still to come, this one included. Call it once per checkpoint."""
        begun = self.path.with_name("checkpoints.jsonl")
        with begun.open("a") as checkpoints:
            checkpoints.write(json.dumps({"launch": self.launch["id"]}) + "\n")
        started = sum(1 for line in begun.read_text().splitlines() if json.loads(line)["launch"] == self.launch["id"])
        return self.left() / max(self.launch["checkpoints"] - started + 1, 1)

    def write(self, call, usd, **details):
        with self.path.open("a") as ledger:
            ledger.write(json.dumps({"launch": self.launch["id"], "call": call, "usd": usd, **details}) + "\n")
            ledger.flush()
            os.fsync(ledger.fileno())


def refused():
    """What Claude Code prints when its budget is used up. SlopCodeBench needs a result line when Claude Code is not started at all."""
    return {"type": "result", "subtype": "error_max_budget_usd", "is_error": True, "total_cost_usd": 0,
            "usage": {"input_tokens": 0, "output_tokens": 0, "cache_creation_input_tokens": 0, "cache_read_input_tokens": 0}}


def run_claude(arguments, usd, root):
    """Runs Claude Code and returns its exit code, whether the model answered at all, and the result line or None."""
    answered, result = False, None
    command = ["claude", "--max-budget-usd", f"{usd:.2f}", *arguments]
    with subprocess.Popen(command, cwd=root, stdout=subprocess.PIPE, text=True, env=environment()) as claude:
        for line in claude.stdout:
            sys.stdout.write(line)
            sys.stdout.flush()
            answered = answered or '"type":"assistant"' in line
            if '"type":"result"' in line:
                result = json.loads(line)
    return claude.returncode, answered, result


def closing(answered, result):
    """The ledger's last word on a call: its cost and how it ended. None when it died after an answer: then its whole limit counts."""
    if result is None:
        return None if answered else {"usd": 0, "outcome": "never_started", "message": "Claude Code printed no answer; see stderr.log in the checkpoint's agent directory"}
    failed = result.get("is_error", False)
    outcome = "api_error" if failed and result["subtype"] == "success" else result["subtype"]
    return {"usd": result["total_cost_usd"], "outcome": outcome, "message": str(result.get("result", ""))[:300] if failed else ""}


def run_loop(arguments, ledger, root):
    """The c-lean-run arm. Returns what run_claude does after its transcript is printed, and what the loop did."""
    work = loop.Loop(root, arguments, ledger.allowance(), environment())
    report = work.work()
    sys.stdout.write(work.transcript())
    result = work.result()
    print(json.dumps(result or refused() | {"subtype": "error_during_execution"}), flush=True)
    return (0 if result and not result.get("is_error") else 1), report


def main(arguments):
    arm, root, ledger = os.environ["BENCH_ARM"], Path.cwd(), Ledger(LEDGER)
    left = ledger.left()
    if left < CENT:
        print(json.dumps(refused()), flush=True)
        ledger.write("refused", 0, outcome="error_max_budget_usd")
        return 1
    looped = arm == "c-lean-run"
    call = os.urandom(8).hex()
    if not looped:
        ledger.write(call, left, outcome="started")
    os.environ.update(environment())
    start_repository(root)
    layers.INSTALL[arm](root)
    if looped:
        loop.restore(root)
    commit_start(root)
    problem = layers.broken(arm, root)
    if problem:
        layers.remove(root)
        print(json.dumps(refused()), flush=True)
        ledger.write(call, 0, outcome="layer_broken", message=f"the {arm} hook misses a file that breaks its rules: {problem}")
        return 1
    looping = {}
    if looped:
        code, looping = run_loop(arguments, ledger, root)
    else:
        code, answered, result = run_claude(arguments, left, root)
    report = {"type": "c_lean_bench", "arm": arm, "checks": layers.checks(root), "conflicts": layers.conflicts(root), "failures": layers.failures(root), "loop": looping}
    layers.remove(root)
    end = None if looped else closing(answered, result)
    if end is not None:
        ledger.write(call, **end)
    print(json.dumps(report), flush=True)
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
