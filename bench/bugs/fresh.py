"""The gate on bugs that its mutants were not chosen on. See README.md. Usage: bench/bugs/run fresh [--jobs N] [--sample N]"""
import argparse
import json
import random
import subprocess
import tempfile
import time
import urllib.request
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import contest
import gate
import quix
import report

BENCH = Path(__file__).resolve().parent.parent
SETS = {"quixbugs": quix, "contest": contest}
MODES = {"standard": False, "thorough": True}


def download(folder):
    folder.mkdir(parents=True, exist_ok=True)
    for source in SETS.values():
        for name in source.FILES:
            if not (folder / name).exists():
                urllib.request.urlretrieve(f"{source.URL}/{name}", folder / name)


def cases(name, folder, pool):
    """Every usable case of a set. Finding them runs all submissions on all tests, so the list is kept."""
    path = folder / f"{name}-cases.json"
    if not path.exists():
        path.write_text(json.dumps([case for case in pool.map(SETS[name].case, SETS[name].problems(folder)) if case]))
    return json.loads(path.read_text())


def judged(job):
    """The bug and the correct code with the tests that miss the bug, and the correct code with all tests."""
    source, mode, start, case = job
    weak, full = (SETS[source].test_file(case[kind]) for kind in ("blind", "every"))
    arms = {"missed_bug": (case["wrong"], weak), "weak_tests": (case["good"], weak), "control": (case["good"], full)}
    return {"set": source, "mode": mode, "task": case["task"], "used": True, "followup": None} | {arm: gate.judge(start, *pair) for arm, pair in arms.items()}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sample", type=int, default=72, help="at most N cases of each set, chosen at random with a fixed seed")
    parser.add_argument("--jobs", type=int, default=3)
    options = parser.parse_args()
    folder, out = BENCH / ".work" / "fresh", BENCH / "results"
    download(folder)
    out.mkdir(exist_ok=True)
    version = subprocess.run(["c-lean", "--version"], capture_output=True, text=True, check=True).stdout.strip()
    with tempfile.TemporaryDirectory() as scratch, ProcessPoolExecutor(options.jobs) as pool:
        for mode, thorough in MODES.items():
            gate.template(Path(scratch) / mode, thorough)
        for name in SETS:
            found = cases(name, folder, pool)
            chosen = random.Random(0).sample(found, min(options.sample, len(found)))
            for mode in MODES:
                path = out / f"fresh-{name}-{mode}.jsonl"
                with path.open("w") as file:
                    file.write(json.dumps({"version": version, "date": time.strftime("%Y-%m-%d")}) + "\n")
                    for row in pool.map(judged, [(name, mode, Path(scratch) / mode, case) for case in chosen]):
                        file.write(json.dumps(row) + "\n")
                        file.flush()
                print(f"\n== {name}, {mode} mutants, {len(chosen)} of {len(found)} usable cases\n{report.text(path)}", flush=True)


if __name__ == "__main__":
    main()
