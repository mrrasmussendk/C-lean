"""Check of `tests.mutants: thorough`: which mutants it adds, and that each behaves the same switched in as written in the file.

Run: python3 packages/python/checks/check_thorough.py
"""

import json
import shutil
import subprocess
import sys
import tempfile
import unittest
from collections import Counter
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

import check_switch
from check_mutants import COMMAND, SAMPLE, run_mutants, verify

CODE = '''"""Module text."""
import math


def pick(names: "list[str]", size: int) -> object:
    """Function text."""
    total = 0
    for name in [n.lower() for n in names if n]:
        total += 2
    if size in names and size > 1.5:
        raise ValueError("never mutated")
    assert size, "never mutated"
    text = f"{size} apples"
    return sorted(names, key=len), math.floor(size % 3), "%s" % text, min(size, True)
'''
ADDED = [
    ("0", "(1)"), ("0", "(-1)"), ("n", "True"), ("n.lower()", "(n)"), ("n.lower", "(n.upper)"), ("2", "(-2)"), ("2", "(3)"), ("2", "(1)"),
    ("size in names and size > 1.5", "True"), ("size in names and size > 1.5", "(size > 1.5)"), ("size in names and size > 1.5", "(size in names)"),
    ("size in names", "(size not in names)"), ("1.5", "(2.5)"), ("1.5", "(0.5)"), ("sorted(names, key=len)", "(names)"),
    ("math.floor", "(math.ceil)"), ("size % 3", "(size / 3)"), ("3", "(4)"), ("3", "(2)"), ('"%s"', "('')"), ("min", "(max)"),
]


def set_up(root: Path, mode: str) -> None:
    settings = root / "gate.yaml"
    settings.write_text(settings.read_text(encoding="utf-8") + f"tests:\n  mutants: {mode}\n", encoding="utf-8")


class Thorough(unittest.TestCase):
    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.scratch = Path(folder.name)

    def project(self, name: str) -> Path:
        shutil.copytree(SAMPLE, self.scratch / name / "shop")
        return self.scratch / name / "shop"

    def test_adds_these_mutants_and_keeps_the_usual_ones(self) -> None:
        root = self.project("a")
        (root / "app" / "pick.py").write_text(CODE, encoding="utf-8")
        usual = run_mutants(root, self.scratch / "out", [])
        set_up(root, "thorough")
        every = run_mutants(root, self.scratch / "out", [])
        for mutant in every:
            verify(root, mutant)
        self.assertEqual(len({mutant["id"] for mutant in every}), len(every))
        pairs = [Counter((m["original"], m["replacement"]) for m in found if m["file"] == "app/pick.py") for found in (usual, every)]
        self.assertEqual(pairs[0] - pairs[1], Counter())
        self.assertEqual(pairs[1] - pairs[0], Counter(ADDED))

    def test_a_switched_mutant_behaves_as_the_written_one(self) -> None:
        original, switched = self.project("original"), self.project("switched")
        set_up(original, "thorough")
        set_up(switched, "thorough")
        baseline = check_switch.behaviour(original, {})
        check_switch.gate(switched, ["mutants", "--switch", "--out", str(self.scratch / "out")])
        mutants = json.loads((self.scratch / "out" / "mutants.json").read_text(encoding="utf-8"))["mutants"]
        self.assertEqual(check_switch.behaviour(switched, {}), baseline)
        live = [mutant for mutant in mutants if "status" not in mutant]
        self.assertGreater(len(live), 100)
        with ThreadPoolExecutor(4) as pool:
            results = list(pool.map(lambda mutant: check_switch.behaviour(switched, {"GATE_MUTANT": mutant["id"]}), live))
        for mutant, result in zip(live, results):
            self.assertEqual(result, check_switch.mutated(original, mutant), mutant["id"])

    def test_refuses_another_value(self) -> None:
        root = self.project("b")
        set_up(root, "everything")
        arguments = [str(COMMAND), "mutants", "--root", str(root), "--out", str(self.scratch / "out"), "--config", str(root / "gate.yaml")]
        done = subprocess.run([*arguments, "--architecture", str(root / "architecture.yaml")], capture_output=True, text=True, check=False)
        self.assertEqual(done.returncode, 2)
        self.assertIn("must be standard or thorough", done.stderr)


if __name__ == "__main__":
    sys.exit(unittest.main())
