"""The check after an edit skips work. It must find in a file exactly what the analysis of the whole project finds there."""

import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

PACKAGE = Path(__file__).resolve().parent.parent
SOURCES = {
    "app/base.py": "class Base:\n    def __init__(self, size: int) -> None:\n        self.size = size\n        self._kept = size\n"
    "        self._lost = size\n\n    def grow(self, by: int) -> int:\n        return self.size + by * 7\n",
    "app/child.py": "from app.base import Base\n\n\nclass Child(Base):\n    def twice(self) -> int:\n        return self.grow(self._kept)\n\n\n"
    "def make() -> Child:\n    return Child(None)\n",
    "app/use.py": "from app.child import make\n\n\ndef _unused() -> int:\n    return 0\n\n\ndef _imported() -> int:\n    return 1\n\n\n"
    "def run(flag: bool, other) -> int:\n    child = make()\n    if flag:\n        return child.missing()\n    return child.twice() + other.go()\n",
    "app/last.py": "from app.use import _imported\n\n\ndef outer() -> str:\n    size = 3\n\n    def inner() -> str:\n        return None\n\n    return inner() * size * _imported()\n",
}


def findings(root: Path, edited: str) -> list:
    out = root.parent / "out"
    command = [sys.executable, "-m", "gate_python", "analyze", "--root", str(root), "--out", str(out), "--config", str(root / "gate.yaml"),
               "--architecture", str(root / "architecture.yaml"), "--today", "2026-01-01"]
    subprocess.run(command, check=True, env={**os.environ, "PYTHONPATH": str(PACKAGE), "GATE_EDITED_FILES": edited})
    return json.loads((out / "findings.sarif").read_text())["runs"][0]["results"]


def file_of(result: dict) -> str:
    return result["locations"][0]["physicalLocation"]["artifactLocation"]["uri"]


class EditedFiles(unittest.TestCase):
    def test_one_file_gets_the_findings_of_the_whole_analysis(self):
        with tempfile.TemporaryDirectory() as scratch:
            root = Path(scratch) / "project"
            (root / "app").mkdir(parents=True)
            (root / "gate.yaml").write_text("spec: 1.0\nlanguages: [python]\n")
            (root / "architecture.yaml").write_text("components:\n  - name: app\n    paths: ['app/**']\nedges: []\n")
            for name, text in SOURCES.items():
                (root / name).write_text(text)
            whole = findings(root, "")
            self.assertLessEqual({"DC01", "ER02", "GR01", "DC03", "AR01"}, {result["ruleId"] for result in whole})
            for name in SOURCES:
                with self.subTest(file=name):
                    self.assertEqual([result for result in whole if file_of(result) == name], findings(root, name))


if __name__ == "__main__":
    unittest.main()
