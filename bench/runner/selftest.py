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
CAP = 2.0
KEY_LASTS = {"bare": 5, "c-lean-run": 14}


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


def expires_and_goes_on(arm):
    """The key dies halfway through a run; the same command with a new key finishes it."""
    plan, before = fresh(f"selftest-key-{arm}", [arm]), 0
    try:
        go(plan, serve(CHEAP, key_lasts=KEY_LASTS[arm]), 5.0)
    except BenchError as stopped:
        print(f"    {str(stopped).splitlines()[0]}", flush=True)
        before = run.finished(plan.directory / "runs" / PROBLEM / arm / "1", PROBLEM)
    port = plan.directory / "runs" / PROBLEM / arm / "1/config.yaml"
    server = serve(CHEAP)
    port.write_text(re.sub(r"http://[^\s'\"]+:\d+", address(server), port.read_text()))
    go(plan, server, 5.0)
    return [expect(f"{arm}: an expired key stops the run after {before} checkpoints, a new one finishes it", 0 < before < run.checkpoints(PROBLEM) and run.State(plan.directory).read() == {f"{PROBLEM}/{arm}/1": run.DONE})]


def written(plan, arm):
    """The Python files the arm handed in at its first checkpoint."""
    return "".join(path.read_text() for path in (plan.directory / "runs" / PROBLEM / arm / "1").glob("*/checkpoint_1/snapshot/step_*.py"))


def seen(plan, arm):
    return "".join(json.dumps(line) for path in (plan.directory / "runs" / PROBLEM / arm / "1").glob("*/checkpoint_1/**/stdout.jsonl") for line in lines(path))


def loops(plan):
    """What `c-lean plan` and `c-lean run` did at each checkpoint."""
    paths = sorted((plan.directory / "runs" / PROBLEM / "c-lean-run/1").glob("*/checkpoint_*/**/stdout.jsonl"))
    return [line["loop"] for path in paths for line in lines(path) if line.get("type") == "c_lean_bench"]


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
        expect("c-lean-run: refuses a check that proves nothing, sends the agent back until the check holds",
               len(loops(plan)) == run.checkpoints(PROBLEM) and all(loop["proved"] and loop["rounds"] == 2 and "round 1: still open: checks" in loop["plan"] for loop in loops(plan)) and "on: bool" not in written(plan, "c-lean-run")),
        expect("c-lean-run: what earlier checkpoints checked has to keep working",
               [f"must keep passing: {number}" in loop["run"] for number, loop in enumerate(loops(plan))] == [number > 0 for number in range(run.checkpoints(PROBLEM))]),
        expect("no arm hands in its layer", not [path for path in (plan.directory / "runs").glob("**/snapshot/*") if path.name in ("CLAUDE.md", "gate.yaml", ".claude", ".gate", ".git", "changes", "checks")]),
    ]


def cap_works(plan, cap):
    calls = Ledger(plan.directory / "ledger").calls()
    return [expect("a run whose money ran out is cut, with and without the loop", list(run.State(plan.directory).read().values()) == [run.CUT] * len(plan.arms)),
            expect(f"spending stops at the cap, give or take one answer per run (${sum(call['usd'] for call in calls):.2f} of ${cap:.2f})", sum(call["usd"] for call in calls) < cap + len(plan.arms))]


def main():
    print("The amounts below are invented; the scripted model costs nothing.", flush=True)
    arms, small = fresh("selftest", ["bare", "prompt", "linter", "c-lean", "c-lean-run"]), fresh("selftest-cap", ["bare", "c-lean-run"])
    go(arms, serve(CHEAP), 20.0)
    go(small, serve(DEAR), CAP)
    if not all([*arms_work(arms), *cap_works(small, CAP), *(held for arm in KEY_LASTS for held in expires_and_goes_on(arm))]):
        raise BenchError("the self-test failed. Do not spend money yet.")
    print("Everything works. Next: set a key and run bench/bench run")
