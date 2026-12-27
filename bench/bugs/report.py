"""The figures, with what they are out of and a 95% Wilson interval for each share."""
import json
import math
from collections import Counter

NORMAL = 1.96
ARMS = {"missed_bug": "Real bug, tests miss it", "weak_tests": "Correct code, same weak tests", "control": "Correct code, all its tests"}


def interval(hits, total):
    share, square = hits / total, NORMAL**2
    middle = (share + square / (2 * total)) / (1 + square / total)
    half = NORMAL * math.sqrt(share * (1 - share) / total + square / (4 * total**2)) / (1 + square / total)
    return f"{100 * (middle - half):.0f}–{100 * (middle + half):.0f}%"


def share(hits, total):
    return f"{hits}/{total} ({100 * hits / total:.0f}%, {interval(hits, total)})" if total else "-"


GATES = {
    "Green tests": lambda case: not case["green"],
    "Ruff, strict setup": lambda case: not case["ruff"],
    "100% line coverage": lambda case: not case["lines"],
    "100% line and branch coverage": lambda case: not (case["lines"] and case["branches"]),
    "C-Lean, test check only": lambda case: bool(case["survivors"]),
    "C-Lean, everything": lambda case: case["exit"] == 1,
}


def text(path):
    head, *rows = [json.loads(line) for line in path.read_text().splitlines()]
    used = [row for row in rows if row["used"] and all(row[arm]["green"] for arm in ARMS)]
    broken = [row["task"] for row in used if any(row[arm]["error"] for arm in ARMS)]
    used = [row for row in used if row["task"] not in broken]
    lines = [f"{head['version']} on {head['date']}: {len(rows)} tasks, {len(used)} usable, {len(broken)} left out because C-Lean failed {broken}", "",
             "Blocked by | " + " | ".join(ARMS.values())]
    lines += [f"{name} | " + " | ".join(share(sum(blocks(row[arm]) for row in used), len(used)) for arm in ARMS) for name, blocks in GATES.items()]
    full = [row for row in used if row["missed_bug"]["lines"] and row["missed_bug"]["branches"]]
    lines += ["", f"Missed bugs whose tests cover every line and branch: {len(full)}; test check stops {share(sum(bool(row['missed_bug']['survivors']) for row in full), len(full))}"]
    for arm in ARMS:
        rules = Counter(rule for row in used for rule in set(row[arm]["stops"]))
        lines.append(f"Rules that stop, {arm}: {dict(rules.most_common())}")
    asked = [row["followup"] for row in used if row["followup"]]
    helped = [row for row in asked if row["added"]]
    lines += ["", f"Follow-up: {len(asked)} cases with extra inputs, {len(helped)} where the gate asked for a test that exists",
              f"  tests added per case: {sum(row['added'] for row in helped) / max(1, len(helped)):.1f}",
              f"  bug caught by the tests it asked for: {share(sum(row['caught'] for row in helped), len(helped))} of these, {share(sum(row['caught'] for row in asked), len(asked))} of all",
              f"  by as many random tests: {100 * sum(row['caught_at_random'] for row in helped) / max(1, len(helped)):.0f}% of these, {100 * sum(row['caught_at_random'] for row in asked) / max(1, len(asked)):.0f}% of all"]
    return "\n".join(lines)
