"""How long an agent waits after an edit: `c-lean check --file` on files of real packages. Run it on an idle machine."""
import json
import os
import platform
import random
import statistics
import subprocess
import sys
import tempfile
import time
import zipfile
from pathlib import Path

import gate

PACKAGES = ["click==8.1.8", "flask==3.1.0", "rich==13.9.4", "django==5.1.4"]
FILES = 20


def lines_of(paths):
    return sum(1 for path in paths for line in path.read_text(errors="replace").splitlines() if line.strip())


def unpacked(package, scratch):
    subprocess.run([sys.executable, "-I", "-m", "pip", "download", "-q", "--no-deps", "--only-binary", ":all:", "-d", str(scratch / "wheels"), package], check=True)
    root = scratch / package.split("==")[0]
    wheel = next((scratch / "wheels").glob(f"{root.name}-*.whl"), None) or next((scratch / "wheels").glob(f"{root.name.title()}-*.whl"))
    zipfile.ZipFile(wheel).extractall(root)
    return root


def measured(package, scratch):
    root = unpacked(package, scratch)
    for command in (["git", "init", "-qb", "main"], ["git", "config", "user.name", "Bench"], ["git", "config", "user.email", "bench@example.com"]):
        gate.run(command, root).check_returncode()
    began = time.perf_counter()
    gate.run(["c-lean", "init"], root).check_returncode()
    setup = time.perf_counter() - began
    paths = sorted(path for path in root.rglob("*.py") if lines_of([path]) > 20)
    chosen = random.Random(package).sample(paths, min(FILES, len(paths)))
    times, failed = [], 0
    for path in chosen:
        began = time.perf_counter()
        result = gate.run(["c-lean", "check", "--file", str(path.relative_to(root)), "--json"], root)
        times.append(time.perf_counter() - began)
        failed += json.loads(result.stdout)["exit"] == 2
    return {"package": package, "files": len(list(root.rglob("*.py"))), "lines": lines_of(root.rglob("*.py")), "init": round(setup, 1), "checked": len(times), "failed": failed,
            "median": round(statistics.median(times), 2), "slowest": round(max(times), 2)}


def main():
    print(platform.platform(), os.cpu_count(), "cores")
    with tempfile.TemporaryDirectory() as scratch:
        for package in sys.argv[1:] or PACKAGES:
            print(json.dumps(measured(package, Path(scratch))), flush=True)


if __name__ == "__main__":
    main()
