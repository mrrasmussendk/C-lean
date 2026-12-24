"""Counts the rule violations left in the code each arm handed in. It shows what there is for C-Lean's hooks to do, and is never a score."""
import json
import subprocess
from collections import Counter

from . import plan as plans
from . import setup
from .errors import BenchError
from .report import comparable, shown
from .run import State

INSIDE = setup.BENCH / "runner/audit_inside.py"


def inspect(plan, runs):
    """One container, without a network, reads the saved code and prints what it found."""
    image = f"slop-code:claude_code-{setup.CLAUDE_CODE}-c-lean-{setup.version()}"
    if subprocess.run(["docker", "image", "inspect", image], capture_output=True, check=False).returncode != 0:
        raise BenchError(f"the image {image} is missing. Run `bench/bench setup` first.")
    command = ["docker", "run", "--rm", "--network", "none", "--user", "0:0", "-v", f"{plan.directory / 'runs'}:/runs:ro", "-v", f"{INSIDE}:/audit.py:ro",
               "--entrypoint", "/opt/bench/python/bin/python", image, "-B", "/audit.py", "/runs", *runs]
    return [json.loads(line) for line in setup.output(command).splitlines()]


def table(heading, rows):
    return ["| " + " | ".join(heading) + " |", "|" + " --- |" * len(heading), *("| " + " | ".join(shown(value) for value in row) + " |" for row in rows)]


def text(plan, audits):
    """Per arm: how many violations each step left, and which rules the last step still breaks."""
    steps = {arm: {} for arm in plan.arms}
    for audit in audits:
        steps[audit["run"].split("/")[1]].setdefault(audit["checkpoint"], []).append(audit)
    ends = {arm: [max((audit for audit in audits if audit["run"] == run), key=lambda audit: audit["checkpoint"]) for run in dict.fromkeys(audit["run"] for audit in audits) if run.split("/")[1] == arm]
            for arm in plan.arms}
    left = {arm: Counter(finding["rule"] for audit in ends[arm] for finding in audit["findings"]) for arm in plan.arms}
    lines = {arm: sum(audit["lines"] for audit in ends[arm]) for arm in plan.arms}
    numbers = sorted({audit["checkpoint"] for audit in audits})
    rules = sorted({rule for arm in plan.arms for rule in left[arm]}, key=lambda rule: (-sum(left[arm][rule] for arm in plan.arms), rule))
    return "\n".join([
        f"# Violations left in {plan.name}", "", f"Every arm's code, checked by C-Lean {setup.version()} with the rules that its hooks check after an edit.", "",
        *table(("arm", *(f"step {number}" for number in numbers), "lines, end", "per 100 lines, end", "files not checked"),
               [(arm, *(sum(len(audit["findings"]) for audit in steps[arm].get(number, [])) for number in numbers), lines[arm],
                 100 * sum(left[arm].values()) / lines[arm] if lines[arm] else None, sum(len(audit["unchecked"]) for audit in ends[arm])) for arm in plan.arms]), "",
        "Left at the end, by rule:", "", *table(("rule", *plan.arms), [(rule, *(left[arm][rule] for arm in plan.arms)) for rule in rules]), "",
        "These are C-Lean's own rules, so this cannot show that C-Lean writes better code. It shows how much the written rules leave for the hooks.", ""])


def main(name):
    plan = plans.load(name)
    setup.docker()
    runs = comparable(plan, State(plan.directory).read())
    if not runs:
        raise BenchError(f"no problem has been finished by every arm in bench/results/{name}.")
    print(f"Checking the code of {len(runs)} runs", flush=True)
    audits = inspect(plan, runs)
    missing = set(runs) - {audit["run"] for audit in audits}
    if missing:
        raise BenchError(f"no saved code was found for {', '.join(sorted(missing))}.")
    (plan.directory / "violations.json").write_text(json.dumps(audits, indent=2) + "\n")
    result = text(plan, audits)
    (plan.directory / "violations.md").write_text(result)
    print(f"\n{result}\nWritten to bench/results/{name}/violations.md and violations.json")
