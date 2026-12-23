"""Runs what is left of a plan, one run at a time, within the cap."""
import json
import time

import yaml

from . import setup
from .errors import BenchError
from .ledger import Ledger

SMALLEST = 0.25
BUDGET = "error_max_budget_usd"
DONE, CUT = "done", "cut"


class State:
    """What became of each run: done, or cut because its money ran out. A run that is neither is started or resumed."""

    def __init__(self, directory):
        self.path = directory / "state.json"

    def read(self):
        return json.loads(self.path.read_text()) if self.path.exists() else {}

    def set(self, run, outcome):
        self.path.write_text(json.dumps(self.read() | {run: outcome}, indent=2) + "\n")


def checkpoints(problem):
    return len(yaml.safe_load((setup.WORK / "scb-problems" / problem / "config.yaml").read_text())["checkpoints"])


def finished(directory, problem):
    """The checkpoints SlopCodeBench finished without an error."""
    results = [json.loads(path.read_text()) for path in directory.glob(f"{problem}/checkpoint_*/inference_result.json")]
    return sum(1 for result in results if not result.get("had_error"))


def arguments(plan, run, base_url):
    problem, arm, _ = run.split("/")
    directory = plan.directory / "runs" / run
    if (directory / "config.yaml").exists():
        return ["run", "--resume", str(directory), "--no-evaluate", "--no-live-progress"]
    configs = plan.directory / "configs"
    configs.mkdir(exist_ok=True)
    return ["run", "--agent", str(setup.agent(configs, arm, base_url)), "--environment", str(setup.environment(configs, plan.directory / "ledger")),
            "--prompt", "just-solve", "--model", plan.model, "--problem", problem, "--no-evaluate", "--no-live-progress",
            f"thinking={plan.thinking}", f"save_dir={directory.parent}", f"save_template={directory.name}"]


def outcome(plan, run, call):
    """Whether the run is over. Raises when it stopped for a reason that would stop the next one too."""
    problem = run.split("/")[0]
    if finished(plan.directory / "runs" / run, problem) == checkpoints(problem):
        return DONE
    if call is None:
        raise BenchError(f"{run}: SlopCodeBench stopped before it started Claude Code; the reason is above.")
    if call["outcome"] == BUDGET:
        return CUT
    raise BenchError(f"{run}: Claude Code stopped ({call['outcome']}): {call.get('message') or 'no reason given'}\n"
                     "       Finished checkpoints are kept. If the key expired, set a new one and run the same command again.")


def main(planned, base_url=None):
    plan, cap = planned
    setup.docker()
    for name in setup.SOURCES:
        setup.fetch(name)
    ledger, state = Ledger(plan.directory / "ledger"), State(plan.directory)
    waiting = [run for run in plan.runs() if run not in state.read()]
    print(f"{len(waiting)} of {len(plan.runs())} runs to go. Spent ${ledger.spent():.2f} of ${cap:.2f}. C-Lean {plan.c_lean}, {plan.model}.", flush=True)
    for position, run in enumerate(waiting):
        # The same limit for every run, whatever the earlier ones left over: an arm must not win because it came last.
        share = min(cap / len(plan.runs()), cap - ledger.spent())
        if share < SMALLEST:
            raise BenchError(f"${cap - ledger.spent():.2f} of the cap is left for {len(waiting) - position} runs. Raise it with --cap to go on.")
        started = time.monotonic()
        print(f"[{position + 1}/{len(waiting)}] {run}, at most ${share:.2f}", flush=True)
        problem = run.split("/")[0]
        launch = ledger.allow(run, share, checkpoints(problem) - finished(plan.directory / "runs" / run, problem))
        setup.slop_code(arguments(plan, run, base_url))
        state.set(run, outcome(plan, run, ledger.last_call(launch)))
        print(f"    {state.read()[run]} in {(time.monotonic() - started) / 60:.0f} min, ${ledger.spent(run):.2f}", flush=True)
    print(f"All runs are over. Spent ${ledger.spent():.2f}. Next: bench/bench score {plan.name}")
