"""Proves on this machine that the arms, the hooks and the cap work, with the real Claude Code and a scripted model."""
import json
import os
import platform
import re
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


def fresh(name, arms):
    shutil.rmtree(plans.RESULTS / name, ignore_errors=True)
    return plans.store(plans.Plan(name, "anthropic/sonnet-5", "medium", arms, [PROBLEM], 1, setup.version()))


def go(plan, server, cap):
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


def expires_and_goes_on():
    """The key dies halfway through a run; the same command with a new key finishes it."""
    plan, before = fresh("selftest-key", ["bare"]), 0
    try:
        go(plan, serve(CHEAP, key_lasts=5), 5.0)
    except BenchError as stopped:
        print(f"    {str(stopped).splitlines()[0]}", flush=True)
        before = run.finished(plan.directory / "runs" / PROBLEM / "bare/1", PROBLEM)
    port = plan.directory / "runs" / PROBLEM / "bare/1/config.yaml"
    server = serve(CHEAP)
    port.write_text(re.sub(r"http://[^\s'\"]+:\d+", address(server), port.read_text()))
    go(plan, server, 5.0)
    return [expect(f"an expired key stops the run after {before} checkpoints, a new one finishes it", 0 < before < run.checkpoints(PROBLEM) and run.State(plan.directory).read() == {f"{PROBLEM}/bare/1": run.DONE})]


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
    arms, small = fresh("selftest", ["bare", "prompt", "linter", "c-lean"]), fresh("selftest-cap", ["bare"])
    go(arms, serve(CHEAP), 20.0)
    go(small, serve(DEAR), 1.0)
    if not all([*arms_work(arms), *cap_works(small, 1.0), *expires_and_goes_on()]):
        raise BenchError("the self-test failed. Do not spend money yet.")
    print("Everything works. Next: set a key and run bench/bench run")
