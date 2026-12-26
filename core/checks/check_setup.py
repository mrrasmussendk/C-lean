"""`c-lean init` in a new project: the test command is worked out, so nothing has to be written by hand."""
import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
CODE = "def total(a: int, b: int) -> int:\n    return a + b\n"
UNITTEST = ("import unittest\nfrom app import total\n\n\nclass Tests(unittest.TestCase):\n"
            "    def test_total(self):\n        self.assertEqual(total(1, 2), 3)\n")
PYTEST = 'python3 -m pytest -q --junitxml="$GATE_JUNIT" $GATE_TEST_FILES'
NODE = '--test --test-reporter=junit --test-reporter-destination="$GATE_JUNIT"'


def package(script="", *dev):
    return json.dumps({"scripts": {"test": script}, "devDependencies": {name: "*" for name in dev}})


class SetupChecks(unittest.TestCase):
    def init(self, files):
        """The language's test command, its setup, the CI job and what init said."""
        scratch = tempfile.TemporaryDirectory(prefix="setup-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name).resolve()
        for name, text in files.items():
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(text)
        subprocess.run(["git", "init", "-qb", "main"], cwd=self.root, check=True, timeout=10)
        return self.again()

    def again(self):
        done = self.gate("init")
        self.assertEqual(0, done.returncode, done.stdout + done.stderr)
        tests = yaml.safe_load((self.root / "gate.yaml").read_text())["tests"]
        job = yaml.safe_load((self.root / ".github/workflows/gate.yml").read_text())["jobs"]["gate"]["steps"]
        return tests["commands"], tests["setup"], [step.get("run", "") for step in job], done.stdout

    def gate(self, *args):
        path = f"{REPOSITORY / 'packages/python/bin'}{os.pathsep}{os.environ['PATH']}"
        return subprocess.run([GATE, *args], cwd=self.root, env=os.environ | {"PATH": path, "TMPDIR": str(self.root.parent)},
                              capture_output=True, text=True, timeout=60)

    def test_python_runners(self):
        plain = {"app.py": CODE, "tests/test_app.py": "from app import total\n\n\ndef test_total():\n    assert total(1, 2) == 3\n"}
        project = '[build-system]\nrequires = ["setuptools"]\n[project.optional-dependencies]\ndev = ["pytest"]\n'
        for files, command, setup, machine in (
            (plain, PYTEST, None, "python3 -m pip install pytest"),
            (plain | {"requirements.txt": "x\n"}, PYTEST, None, "python3 -m pip install -r requirements.txt pytest"),
            (plain | {"src/lib.py": CODE, "pyproject.toml": project}, f"PYTHONPATH=src {PYTEST}", None, 'python3 -m pip install ".[dev]" pytest'),
            (plain | {"uv.lock": ""}, f".venv/bin/{PYTEST}", "uv sync --quiet", "python3 -m pip install uv"),
            ({"app.py": CODE, "tests/test_app.py": UNITTEST}, "gate-python unittest --start tests", None, None),
            ({"app.py": CODE, "test_app.py": UNITTEST}, "gate-python unittest", None, None),
        ):
            with self.subTest(command=command, machine=machine):
                commands, setups, job, _ = self.init(files)
                self.assertEqual({"python": command}, commands)
                self.assertEqual({"python": setup} if setup else {}, setups)
                self.assertEqual([machine] if machine else [], [run for run in job if "pip" in run])

    def test_node_runners(self):
        code = {"app.js": "export const one = 1;\n"}
        for files, command, setup in (
            ({"package.json": package("vitest", "vitest"), "package-lock.json": "{}"}, "npx vitest run --reporter=junit", "npm ci"),
            ({"package.json": package("jest", "jest", "jest-junit"), "yarn.lock": ""}, 'JEST_JUNIT_OUTPUT_FILE="$GATE_JUNIT" npx jest', "yarn install"),
            ({"package.json": package("mocha", "mocha"), "pnpm-lock.yaml": ""}, "npx mocha --reporter xunit", "pnpm install --frozen-lockfile"),
            ({"package.json": package("node --import ./x.js --test checks/")}, f"node --import ./x.js {NODE} checks/", None),
            ({"package.json": package("node --test")}, f"node {NODE} $GATE_TEST_FILES", None),
            ({"a.test.js": "import test from 'node:test';\n"}, f"node {NODE} $GATE_TEST_FILES", None),
        ):
            with self.subTest(command=command):
                commands, setups, _, _ = self.init(code | files)
                self.assertTrue(commands["javascript"].startswith(command), commands)
                self.assertEqual({"javascript": setup} if setup else {}, setups)

    def test_one_csharp_test_project(self):
        project = '<Project Sdk="Microsoft.NET.Sdk"><ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /></ItemGroup></Project>'
        commands, setups, _, _ = self.init({"tests/A.Tests/A.Tests.csproj": project, "A.cs": "class A;\n"})
        self.assertEqual({"csharp": 'dotnet test "tests/A.Tests/A.Tests.csproj" ${GATE_BUILT:+--no-build} --logger "trx;LogFileName=$GATE_JUNIT"'}, commands)
        self.assertEqual({"csharp": 'dotnet restore "tests/A.Tests/A.Tests.csproj"'}, setups)
        two = self.init({"a/A.csproj": project, "b/B.csproj": project, "A.cs": "class A;\n"})
        self.assertEqual({}, two[0])
        self.assertIn("2 test projects were found", two[3])

    def test_an_unknown_runner_is_left_to_a_person(self):
        code = {"app.js": "export const one = 1;\n"}
        for script, dev, hint in (("ava", ["ava"], "must write JUnit XML"), ("jest", ["jest"], "npm install --save-dev jest-junit"), ("tsc && node --test", [], "must write JUnit XML")):
            with self.subTest(script):
                commands, _, _, said = self.init(code | {"package.json": package(script, *dev)})
                self.assertEqual({}, commands)
                self.assertIn(hint, said)
                self.assertIn("Next step: edit tests.commands in gate.yaml (javascript)", said)

    def test_running_it_again_fills_in_what_was_missing_and_keeps_what_is_set(self):
        self.assertEqual({}, self.init({"app.py": CODE})[0])
        (self.root / "test_app.py").write_text(UNITTEST)
        self.assertEqual({"python": "gate-python unittest"}, self.again()[0])
        config = self.root / "gate.yaml"
        config.write_text(config.read_text().replace("gate-python unittest", "tools/mine"))
        self.assertEqual({"python": "tools/mine"}, self.again()[0])

    def test_an_environment_in_the_project_is_not_its_source(self):
        commands = self.init({"app.py": CODE, "test_app.py": UNITTEST, ".venv/lib/site.js": "1;\n", ".venv/lib/conftest.py": "import pytest\n"})[0]
        self.assertEqual({"python": "gate-python unittest"}, commands)

    def test_the_first_check_works_without_an_edit(self):
        self.init({"app.py": CODE, "tests/test_app.py": UNITTEST, ".gitignore": "__pycache__/\n"})
        for message, code in (("Base", CODE), ("Work", CODE.replace("a + b", "b + a"))):
            (self.root / "app.py").write_text(code)
            subprocess.run(["git", "add", "."], cwd=self.root, check=True, timeout=10)
            subprocess.run(["git", "-c", "user.name=Dana", "-c", "user.email=d@example.invalid", "commit", "-qm", message], cwd=self.root, check=True, timeout=10)
        done = self.gate("check", "--base", "HEAD^", "--stage", "tests")
        self.assertEqual(0, done.returncode, done.stdout + done.stderr)
        self.assertIn("2 mutants, 0 survived", done.stderr)


if __name__ == "__main__":
    unittest.main()
