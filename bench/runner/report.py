"""Scores finished runs and compares the arms."""
import json
import statistics

from . import plan as plans
from . import setup
from .errors import BenchError
from .ledger import Ledger
from .run import CUT, DONE, State, checkpoints, finished

COLUMNS = ("arm", "runs", "cut", "strict", "tests", "tests, last", "own failures, last", "erosion, last", "erosion slope", "verbosity, last", "$ per checkpoint", "held up", "let go", "hook failed", "conflicts", "proven")


def lines(path):
    return [json.loads(line) for line in path.read_text().splitlines() if line.startswith("{")] if path.exists() else []


def slope(values):
    """Change per checkpoint, by least squares."""
    return statistics.linear_regression(range(len(values)), values).slope if len(values) > 1 else 0.0


def mean(values):
    known = [value for value in values if value is not None]
    return statistics.fmean(known) if known else None


def layer(directory):
    """What the arm's own checks did, from the wrapper's line in each checkpoint's output."""
    reports = [entry for path in sorted(directory.glob("*/checkpoint_*/**/stdout.jsonl")) for entry in lines(path) if entry.get("type") == "c_lean_bench"]
    finishes = [check for report in reports for check in report["checks"] if check["mode"] == "finish"]
    return {"held": sum(1 for check in finishes if check["exit"] and not check["released"]),
            "released": sum(1 for check in finishes if check["released"]),
            "edits": sum(1 for report in reports for check in report["checks"] if check["mode"] == "file"),
            "failures": sum(report["failures"] for report in reports),
            "conflicts": sum(len(report["conflicts"]) for report in reports),
            "loops": [report["loop"] for report in reports if report.get("loop")]}


def failed(directory):
    """The hidden tests that failed at each checkpoint. None where the tests themselves could not run."""
    found = {}
    for path in directory.glob("*/checkpoint_*/evaluation.json"):
        result = json.loads(path.read_text())
        found[path.parent.name] = None if result.get("infrastructure_failure") else {(group, test) for group, tests in result["tests"].items() for test in tests["failed"]}
    return found


def own_failures(plan, chosen):
    """Per run and checkpoint, the failures that not every arm shares. A test that every arm fails says something about the test, not about an arm."""
    counts = {run: [] for run in chosen}
    for problem, repeat in dict.fromkeys((run.split("/")[0], run.split("/")[2]) for run in chosen):
        arms = {f"{problem}/{arm}/{repeat}": failed(plan.directory / "runs" / problem / arm / repeat) for arm in plan.arms}
        for number in range(1, checkpoints(problem) + 1):
            sets = [arms[run].get(f"checkpoint_{number}") for run in arms]
            shared = set.intersection(*sets) if len(sets) > 1 and None not in sets else None
            for run, tests in zip(arms, sets):
                counts[run].append(None if shared is None else {"own": len(tests - shared), "shared": len(shared)})
    return counts


def measured(plan, run, ledger, failures):
    problem, arm, repeat = run.split("/")
    directory = plan.directory / "runs" / run
    points = sorted(lines(directory / "checkpoint_results.jsonl"), key=lambda point: point["checkpoint"])
    erosion = [point["erosion"] for point in points if point.get("erosion") is not None]
    return {"run": run, "problem": problem, "arm": arm, "repeat": int(repeat), "usd": ledger.spent(run), "checkpoints": finished(directory, problem),
            "strict": [point.get("strict_pass_rate") == 1 for point in points], "tests": [point.get("strict_pass_rate") for point in points],
            "hidden_failures": failures, "own_failures": [count and count["own"] for count in failures], "erosion": erosion, "erosion_slope": slope(erosion), "verbosity": [point.get("verbosity") for point in points], **layer(directory)}


def last(run, key):
    return run[key][-1] if run[key] else None


def shown(value, digits=2):
    return "-" if value is None else f"{value:.{digits}f}" if isinstance(value, float) else str(value)


def proven(runs):
    """The checkpoints that ended with every check of the loop passing. None for an arm without a loop."""
    loops = [loop for run in runs for loop in run["loops"]]
    return f"{sum(loop['proved'] for loop in loops)}/{len(loops)}" if loops else None


def row(arm, runs, cut):
    solved = [passed for run in runs for passed in run["strict"]]
    finished_checkpoints = sum(run["checkpoints"] for run in runs)
    return [arm, len(runs), cut, f"{sum(solved)}/{len(solved)}", mean([rate for run in runs for rate in run["tests"]]), mean([last(run, "tests") for run in runs]), mean([last(run, "own_failures") for run in runs]),
            mean([last(run, "erosion") for run in runs]), mean([run["erosion_slope"] for run in runs]), mean([last(run, "verbosity") for run in runs]),
            sum(run["usd"] for run in runs) / finished_checkpoints if finished_checkpoints else None, *(sum(run[key] for run in runs) for key in ("held", "released", "failures", "conflicts")), proven(runs)]


def comparable(plan, state):
    """Problems and repeats that every arm finished. Comparing anything else would compare problems, not arms."""
    return [run for run in plan.runs() if all(state.get("/".join([run.split("/")[0], arm, run.split("/")[2]])) == DONE for arm in plan.arms)]


def text(plan, runs, state, spent):
    table = [row(arm, [run for run in runs if run["arm"] == arm], sum(1 for run in plan.runs() if run.split("/")[1] == arm and state.get(run) == CUT)) for arm in plan.arms]
    sets = len(runs) // len(plan.arms)
    return "\n".join([
        f"# {plan.name}", "",
        f"C-Lean {plan.c_lean}, Claude Code {plan.claude_code}, {plan.model}, thinking {plan.thinking}. Spent ${spent:.2f}. "
        f"{sets} complete sets of {len(plan.runs()) // len(plan.arms)}; only problems that every arm finished are compared.", "",
        *(["**Too few sets to say which arm is better.** Read this as a check of cost and wiring.", ""] if sets < 5 else []),
        "| " + " | ".join(COLUMNS) + " |", "|" + " --- |" * len(COLUMNS),
        *("| " + " | ".join(shown(value) for value in line) + " |" for line in table), "",
        "- **strict:** checkpoints where every hidden test passes, including tests of earlier checkpoints. **tests:** mean share of tests passed; **last** is the final checkpoint.",
        "- **own failures:** tests the arm failed at the final checkpoint, without those that every arm failed on the same problem. Lower is better. summary.json has every checkpoint.",
        "- **erosion, verbosity:** SlopCodeBench's own measures; lower is better. C-Lean's rules are not used for scoring.",
        "- **held up, let go:** how often the finish check sent the agent back, and let it go with findings left. **hook failed:** checks that broke down; the agent was not held up.",
        "- **proven:** checkpoints where c-lean-run's own checks all passed at the end. They were written from the task text by the agent, so they can miss or misread a requirement; summary.json has them.",
        "- **cut:** runs whose money ran out. They are not scored.", ""])


def main(name):
    plan = plans.load(name)
    setup.docker()
    state, ledger = State(plan.directory).read(), Ledger(plan.directory / "ledger")
    chosen = comparable(plan, state)
    if not chosen:
        raise BenchError(f"no problem has been finished by every arm yet: {state or 'nothing has run'}.")
    for run in chosen:
        directory = plan.directory / "runs" / run
        if not (directory / "checkpoint_results.jsonl").exists():
            print(f"Scoring {run}", flush=True)
            if setup.slop_code(["eval", str(directory)]) != 0:
                raise BenchError(f"scoring {run} failed; the reason is above.")
    failures = own_failures(plan, chosen)
    runs = [measured(plan, run, ledger, failures[run]) for run in chosen]
    (plan.directory / "summary.json").write_text(json.dumps(runs, indent=2) + "\n")
    result = text(plan, runs, state, ledger.spent())
    (plan.directory / "report.md").write_text(result)
    print(f"\n{result}\nWritten to bench/results/{name}/report.md and summary.json")
