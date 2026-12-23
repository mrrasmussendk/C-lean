"""
Runs in the benchmark's container: checks finished code with C-Lean's per-file rules, whatever arm wrote it. One line of JSON per
checkpoint. Usage: audit_inside.py <directory with the runs> <problem/arm/repeat> ...
"""
import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

sys.path.insert(0, "/opt/bench")
import layers  # noqa: E402  The container's own, so that the code is judged under the settings the c-lean arm works with.


def check(root, file):
    """The findings that would send an agent back, or None when C-Lean could not check the file."""
    result = subprocess.run([layers.C_LEAN, "check", "--file", file, "--json"], cwd=root, capture_output=True, text=True, check=False)
    try:
        report = json.loads(result.stdout)
    except json.JSONDecodeError:
        return None
    return None if report["error"] else [{key: finding[key] for key in ("rule", "severity", "file", "line", "message")} for finding in report["findings"] if finding["stops"]]


def audited(snapshot):
    """Set up while the repository is empty: `c-lean init` accepts whatever is there already."""
    with tempfile.TemporaryDirectory() as scratch:
        root = Path(scratch) / "workspace"
        root.mkdir()
        subprocess.run(["git", "init", "-q", "-b", "main"], cwd=root, check=True)
        layers.initialize(root)
        shutil.copytree(snapshot, root, dirs_exist_ok=True)
        unreadable = layers.unreadable(root)
        with (root / ".c-leanignore").open("a") as ignored:
            ignored.write("".join(f"{name}\n" for name in unreadable))
        files = [name for name in sorted(path.relative_to(root).as_posix() for path in Path(root).rglob("*.py")) if name not in unreadable and not name.startswith((".venv/", "venv/"))]
        results = {name: check(root, name) for name in files}
        return {"lines": sum(1 for name in files for line in (root / name).read_text(errors="replace").splitlines() if line.strip()),
                "unchecked": [*unreadable, *(name for name, findings in results.items() if findings is None)],
                "findings": [finding for findings in results.values() for finding in findings or []]}


def main(runs, names):
    for name in names:
        for snapshot in sorted((runs / name).glob("*/checkpoint_*/snapshot"), key=lambda path: int(path.parent.name.split("_")[1])):
            print(json.dumps({"run": name, "checkpoint": int(snapshot.parent.name.split("_")[1]), **audited(snapshot)}), flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]), sys.argv[2:])
