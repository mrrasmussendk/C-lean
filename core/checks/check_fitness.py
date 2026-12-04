"""Fitness regression checks against the built CLI.

Run: dotnet build core -c Release && python3 core/checks/check_fitness.py
"""

import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core" / "bin" / "gate"
FIXTURE = REPOSITORY / "corpus" / "contract" / "fitness-holds"


class FitnessChecks(unittest.TestCase):
    def setUp(self) -> None:
        scratch = tempfile.TemporaryDirectory(prefix="fitness-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name) / "repository"
        shutil.copytree(FIXTURE, self.root)

    def define(self, limits: str, severity: str = "block") -> None:
        (self.root / ".gate/fitness/APP-LINES.yaml").write_text(
            "id: APP-LINES\ndefinition: Check the measured value\n"
            f"severity: {severity}\ncommand: tools/app-lines\n{limits}\n",
            encoding="utf-8",
        )

    def measure(self, value: str) -> None:
        (self.root / "tools/app-lines").write_text(
            f"#!/bin/sh\necho measured > fitness-ran\necho '{value}'\n",
            encoding="utf-8",
        )

    def invoke(self, *arguments: str) -> subprocess.CompletedProcess:
        (self.root / "fitness-ran").unlink(missing_ok=True)
        return subprocess.run(
            [str(GATE), *arguments, "--root", str(self.root)],
            capture_output=True, text=True, check=False, timeout=15,
        )

    def expect_exit(self, expected: int, *arguments: str) -> subprocess.CompletedProcess:
        result = self.invoke(*arguments)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result

    def test_acknowledgements_and_baselines_preserve_precision(self) -> None:
        self.define("max: 0", severity="warn")
        for filename in ("acks.yaml", "baseline.yaml"):
            protected = self.root / ".gate" / filename
            for value in ("1", "1.0001", "1.0004", "1.0000000000000002"):
                with self.subTest(file=filename, value=value):
                    self.measure(value)
                    protected.write_text('fingerprints: ["APP-LINES|1"]\n', encoding="utf-8")
                    self.expect_exit(0 if value == "1" else 1, "check", "--offline", "--stage", "fitness")
                    protected.write_text(f'fingerprints: ["APP-LINES|{value}"]\n', encoding="utf-8")
                    result = self.expect_exit(0, "check", "--offline", "--stage", "fitness")
                    self.assertIn(f"measured {value},", result.stdout)
            protected.unlink()

    def test_present_numeric_fields_must_be_finite_scalars(self) -> None:
        self.measure("20")
        for key in ("max", "min", "timeout_seconds"):
            other_limit = "min: 0" if key == "max" else "max: 50"
            for value in ("[10]", "{value: 10}", "", "null", "''", "NaN", "Infinity", "1e999", "true", "oops"):
                with self.subTest(key=key, value=value):
                    self.define(f"{other_limit}\n{key}: {value}")
                    result = self.expect_exit(2, "fitness")
                    self.assertIn(f"`{key}`", result.stderr)
                    self.assertFalse((self.root / "fitness-ran").exists())

    def test_valid_limits_and_optional_numeric_fields(self) -> None:
        self.measure("20")
        for limits, expected in (("max: 20", 0), ("min: 20", 0), ("max: 1e1", 1), ("min: 21", 1), ("max: 20\nmin: 0\ntimeout_seconds: 1.5", 0)):
            with self.subTest(limits=limits):
                self.define(limits)
                self.expect_exit(expected, "fitness")

    def test_other_stages_do_not_execute_fitness_commands(self) -> None:
        self.define("max: 10")
        self.measure("invalid")
        for stage in ("rules", "delta", "tests", "trace", "judge"):
            with self.subTest(stage=stage):
                self.expect_exit(0, "check", "--offline", "--stage", stage)
                self.assertFalse((self.root / "fitness-ran").exists())

    def test_default_all_and_fitness_stages_execute_fitness_commands(self) -> None:
        self.define("max: 10")
        self.measure("invalid")
        for selection in ((), ("--stage", "all"), ("--stage", "fitness")):
            with self.subTest(selection=selection):
                result = self.expect_exit(2, "check", "--offline", *selection)
                self.assertIn("not a number", result.stderr)
                marker = self.root / "fitness-ran"
                self.assertTrue(marker.exists())


if __name__ == "__main__":
    unittest.main()
