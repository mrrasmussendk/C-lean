"""Does the gate stop a real bug that the tests miss? See README.md. Usage: bench/bugs/run [--first N] [--jobs N] [--thorough]"""
import argparse
import json
import subprocess
import tempfile
import time
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import cases
import dataset
import gate
import report

HERE = Path(__file__).resolve().parent


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--first", type=int, default=None, help="only the first N tasks, to try it out")
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--thorough", action="store_true", help="with `tests.mutants: thorough`")
    options = parser.parse_args()
    sums = dataset.download(HERE.parent / ".work" / "bugs")
    data = HERE.parent / ".work" / "bugs"
    work, inputs = dataset.tasks(data)[: options.first], dataset.extra_inputs(data)
    out = HERE.parent / "results" / ("bugs-thorough.jsonl" if options.thorough else "bugs.jsonl")
    out.parent.mkdir(exist_ok=True)
    version = subprocess.run(["c-lean", "--version"], capture_output=True, text=True, check=True).stdout.strip()
    with tempfile.TemporaryDirectory() as scratch, ProcessPoolExecutor(options.jobs) as pool, out.open("w") as file:
        start = Path(scratch) / "start"
        gate.template(start, options.thorough)
        file.write(json.dumps({"version": version, "date": time.strftime("%Y-%m-%d"), "data": sums}) + "\n")
        for row in pool.map(cases.judged, [(task, start, inputs.get(task["entry_point"])) for task in work]):
            file.write(json.dumps(row) + "\n")
            file.flush()
    print(report.text(out))


if __name__ == "__main__":
    main()
