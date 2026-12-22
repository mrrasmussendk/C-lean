"""Runs a native package. The only module that starts processes."""

import os
import subprocess
from dataclasses import dataclass
from pathlib import Path

TODAY = "2026-01-01"
MAX_JOBS = 8


def corpus_jobs() -> int:
    value = os.environ.get("GATE_CORPUS_JOBS", "1")
    if value not in {str(n) for n in range(1, MAX_JOBS + 1)}:
        raise ValueError(f"GATE_CORPUS_JOBS must be an integer from 1 to {MAX_JOBS}")
    return int(value)


@dataclass(frozen=True)
class Analysis:
    command: Path
    config: Path
    architecture: Path


@dataclass(frozen=True)
class Result:
    code: int
    output: str
    error: str


def run(arguments: list[str]) -> Result:
    completed = subprocess.run(arguments, capture_output=True, text=True, check=False)
    return Result(completed.returncode, completed.stdout, completed.stderr)


def analyze(analysis: Analysis, root: Path, out: Path) -> str:
    arguments = [str(analysis.command), "analyze", "--root", str(root), "--out", str(out)]
    arguments += ["--config", str(analysis.config), "--architecture", str(analysis.architecture)]
    arguments += ["--today", TODAY]
    result = run(arguments)
    if result.code == 0:
        return ""
    return f"`{' '.join(arguments)}` exited with code {result.code}: {result.error.strip() or 'nothing on standard error'}"
