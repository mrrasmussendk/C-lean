"""
What c-lean finds as `claude` in the c-lean-run arm: one turn of the real Claude Code with the flags SlopCodeBench chose, the
session and prompt c-lean chose, and the money of the run. It hands c-lean the result line and keeps everything else for the transcript.
"""
import json
import os
import subprocess
import sys
from pathlib import Path

import agent

SCRATCH = Path(os.environ["BENCH_SCRATCH"])


def real():
    """The environment in which `claude` is Claude Code again, also for what the agent starts itself."""
    known = {name: value for name, value in os.environ.items() if not name.startswith("BENCH_")}
    return known | {"PATH": os.pathsep.join(part for part in os.environ["PATH"].split(os.pathsep) if part != "/opt/bench/turns")}


def earlier(session):
    """What this session had cost before: Claude Code reports the sum of a resumed session."""
    path = SCRATCH / "results.jsonl"
    known = [json.loads(line) for line in path.read_text().splitlines()] if path.exists() else []
    return max((turn["total_cost_usd"] for turn in known if turn.get("session_id") == session), default=0)


def main(arguments):
    ledger = agent.Ledger(agent.LEDGER)
    left, call = ledger.left(), os.urandom(8).hex()
    session = arguments[arguments.index("--resume") + 1] if "--resume" in arguments else ""
    if left < agent.CENT:
        ledger.write(call, 0, outcome="error_max_budget_usd")
        return finish(agent.refused(), 0)
    ledger.write(call, left, outcome="started")
    answered, result = False, None
    command = ["claude", "--max-budget-usd", f"{left:.2f}", *json.loads(os.environ["BENCH_FLAGS"]), "--print", *(["--resume", session] if session else [])]
    with (SCRATCH / "stream.jsonl").open("a") as stream, subprocess.Popen(command, stdin=sys.stdin, stdout=subprocess.PIPE, text=True, env=real()) as claude:
        for line in claude.stdout:
            answered = answered or '"type":"assistant"' in line
            if '"type":"result"' in line:
                result = json.loads(line)
            else:
                stream.write(line)
                stream.flush()
    usd = result["total_cost_usd"] - earlier(session) if result else 0
    end = agent.closing(answered, result and result | {"total_cost_usd": usd})
    if end is not None:
        ledger.write(call, **end)
    return finish(result, usd) if result else 1


def finish(result, usd):
    with (SCRATCH / "results.jsonl").open("a") as results:
        results.write(json.dumps(result | {"bench_usd": usd, "bench_usage": result["usage"]}) + "\n")
    print(json.dumps(result), flush=True)
    return 1 if result.get("is_error") else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
