"""Checks one case the way a pull request is checked: a repository, a change record, a commit, and every gate on it."""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

RUFF = Path(__file__).resolve().parent.parent / "container" / "ruff.toml"
RECORD = """id: solution
reason: feature
actor: maintainer
acceptance: [The function does what its docstring says.]
delta: {add: [], remove: []}
tests: {modify: [], delete: []}
"""
BEFORE = {
    ".gitignore": "__pycache__/\n.coverage\ncoverage.json\n",
    "src/__init__.py": "",
    "src/about.py": '"""The project before the change."""\n\n\ndef version() -> str:\n    return "1"\n',
    "tests/__init__.py": "",
    "tests/test_about.py": 'from src.about import version\n\n\ndef test_version():\n    assert version() == "1"\n',
}


def run(command, root, **options):
    # `c-lean init` writes `python3 -m pytest`, and that has to be the Python this runs on.
    path = f"{Path(sys.executable).parent}{os.pathsep}{os.environ['PATH']}"
    environment = os.environ | {"PATH": path, "GATE_AUTO_UPDATE": "0"}
    return subprocess.run(command, cwd=root, capture_output=True, text=True, env=environment, check=False, **options)


def commit(root, message):
    for command in (["git", "add", "-A"], ["git", "commit", "-qm", message]):
        run(command, root).check_returncode()


def template(folder, thorough=False):
    """The project before the change, set up with `c-lean init` and its defaults, or with the thorough mutants."""
    for name, text in BEFORE.items():
        path = folder / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)
    for command in (["git", "init", "-qb", "main"], ["git", "config", "user.name", "Bench"], ["git", "config", "user.email", "bench@example.com"]):
        run(command, folder).check_returncode()
    commit(folder, "The project")
    run(["c-lean", "init"], folder).check_returncode()
    if thorough:
        settings = folder / "gate.yaml"
        settings.write_text(settings.read_text().replace("\ntests:\n", "\ntests:\n  mutants: thorough\n", 1))
        assert "mutants: thorough" in settings.read_text()
    commit(folder, "Add C-Lean")
    run(["git", "tag", "before"], folder).check_returncode()


def judge(start, module, tests):
    """What each gate says about this code with these tests."""
    with tempfile.TemporaryDirectory() as scratch:
        root = Path(scratch) / "project"
        shutil.copytree(start, root)
        (root / "changes").mkdir(exist_ok=True)
        (root / "changes" / "solution.yaml").write_text(RECORD)
        commit(root, "Describe the change")
        (root / "src" / "solution.py").write_text(module)
        (root / "tests" / "test_solution.py").write_text(tests)
        commit(root, "Add the solution")
        began = time.perf_counter()
        # --keep-going: the tests are judged also when a style rule already blocks, so that the two can be told apart.
        report = json.loads(run(["c-lean", "check", "--base", "before", "--keep-going", "--json"], root).stdout)
        seconds = time.perf_counter() - began
        return {"exit": report["exit"], "error": report["error"], "seconds": round(seconds, 2), "stops": [finding["rule"] for finding in report["findings"] if finding["stops"]],
                "survivors": [finding["message"] for finding in report["findings"] if finding["rule"].startswith("C4") and finding["stops"]],
                "mutants": _mutants(root), **_others(root)}


def _mutants(root):
    """Every mutant the gate made, with its status and enough to build it again."""
    out = root / ".gate" / "out" / "python"
    if not (out / "mutation.json").exists():
        return []
    files = json.loads((out / "mutation.json").read_text())["files"]
    status = {mutant["id"]: mutant["status"] for file in files.values() for mutant in file["mutants"]}
    rows = json.loads((out / "mutants.json").read_text())["mutants"]
    return [{key: row[key] for key in ("start", "end", "replacement", "context", "mutator")} | {"status": status.get(row["id"], "missing")} for row in rows]


def _others(root):
    """The usual gates: green tests, full line and branch coverage of the new file, and the strict Ruff setup of the agent benchmark."""
    tests = run([sys.executable, "-m", "coverage", "run", "--branch", "--include=src/solution.py", "-m", "pytest", "-q", "-p", "no:cacheprovider", "tests"], root)
    run([sys.executable, "-m", "coverage", "json", "-o", "coverage.json"], root)
    total = json.loads((root / "coverage.json").read_text())["totals"]
    ruff = run([sys.executable, "-m", "ruff", "check", "--no-cache", "--config", str(RUFF), "src/solution.py"], root)
    return {"green": tests.returncode == 0, "lines": total["covered_lines"] == total["num_statements"], "branches": total["covered_branches"] == total["num_branches"], "ruff": ruff.returncode == 0}
