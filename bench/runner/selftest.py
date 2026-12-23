"""Proves on this machine that the arms, the hooks and the cap work, with the real Claude Code and a scripted model."""
import json
import os
import platform
import shutil

from . import plan as plans
from . import run, setup
from .errors import BenchError
from .fake_model import serve
from .ledger import Ledger
from .report import layer, lines

PROBLEM = "file_backup"
KEY = "not-a-key"
CHEAP, DEAR = 1000, 200_000


def address(server):
    host = "172.17.0.1" if platform.system() == "Linux" else "host.docker.internal"
    return f"http://{host}:{server.server_port}"


def go(name, arms, usage, cap):
    shutil.rmtree(plans.RESULTS / name, ignore_errors=True)
    plan = plans.store(plans.Plan(name, "anthropic/sonnet-5", "medium", arms, [PROBLEM], 1, setup.version()))
    server = serve(usage)
    real = os.environ.get("ANTHROPIC_API_KEY")
    os.environ["ANTHROPIC_API_KEY"] = KEY
    try:
        run.main((plan, cap), address(server))
    finally:
        server.shutdown()
        if real is None:
            del os.environ["ANTHROPIC_API_KEY"]
        else:
            os.environ["ANTHROPIC_API_KEY"] = real
    return plan


def written(plan, arm):
    """The Python files the arm handed in at its first checkpoint."""
    return "".join(path.read_text() for path in (plan.directory / "runs" / PROBLEM / arm / "1").glob("*/checkpoint_1/snapshot/step_*.py"))


def seen(plan, arm):
    return "".join(json.dumps(line) for path in (plan.directory / "runs" / PROBLEM / arm / "1").glob("*/checkpoint_1/**/stdout.jsonl") for line in lines(path))


def expect(name, holds):
    print(f"  {'ok  ' if holds else 'FAIL'} {name}", flush=True)
    return holds


def arms_work(plan):
    acted = {arm: layer(plan.directory / "runs" / PROBLEM / arm / "1") for arm in plan.arms}
    return [
        expect("every arm finished every checkpoint", all(value == run.DONE for value in run.State(plan.directory).read().values()) and len(run.State(plan.directory).read()) == len(plan.arms)),
        expect("bare and prompt: nothing checks the agent, the bad code stays", all("on: bool" in written(plan, arm) and acted[arm]["held"] == 0 for arm in ("bare", "prompt"))),
        expect("linter: checks edits, sends the agent back, the code is repaired", acted["linter"]["edits"] > 0 and acted["linter"]["held"] > 0 and "on: bool" not in written(plan, "linter")),
        expect("c-lean: checks edits, sends the agent back, the code is repaired", acted["c-lean"]["edits"] > 0 and acted["c-lean"]["held"] > 0 and "on: bool" not in written(plan, "c-lean")),
        expect("every finish check let go only of clean code, and no hook failed", all(acted[arm]["released"] == acted[arm]["failures"] == 0 for arm in ("linter", "c-lean"))),
        expect("c-lean: refuses an edit of gate.yaml", "gate.yaml is protected" in seen(plan, "c-lean")),
        expect("no arm hands in its layer", not [path for path in (plan.directory / "runs").glob("**/snapshot/*") if path.name in ("CLAUDE.md", "gate.yaml", ".claude", ".gate", ".git")]),
    ]


def cap_works(plan, cap):
    calls = Ledger(plan.directory / "ledger").calls()
    return [expect("a run whose money ran out is cut", run.CUT in run.State(plan.directory).read().values()),
            expect(f"spending stops at the cap, give or take one answer (${sum(call['usd'] for call in calls):.2f} of ${cap:.2f})", sum(call["usd"] for call in calls) < cap + 1)]


def main():
    print("The amounts below are invented; the scripted model costs nothing.", flush=True)
    arms = go("selftest", ["bare", "prompt", "linter", "c-lean"], CHEAP, 20.0)
    small = go("selftest-cap", ["bare"], DEAR, 1.0)
    if not all([*arms_work(arms), *cap_works(small, 1.0)]):
        raise BenchError("the self-test failed. Do not spend money yet.")
    print("Everything works. Next: set a key and run bench/bench run")
