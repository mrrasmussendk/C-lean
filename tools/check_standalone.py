"""Exercise the shipped archive with Python and OS tools, but no dotnet/node/npm on PATH.

Usage: python3 tools/check_standalone.py dist/releases/c-lean-<rid>.tar.gz
Requires Python 3.13+ and PyYAML. Also runs all offline core contract fixtures.
"""
import json
import os
import shutil
import shlex
import subprocess
import sys
import tempfile
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[1]
TOOLS = "sh ln readlink dirname awk tar gzip cat tr chmod cp mv rm mkdir mktemp sed uname basename git env wc grep find sort head tail cut sleep date xcrun".split()


def main(archive):
    with tempfile.TemporaryDirectory(prefix="c-lean-standalone-") as temporary:
        scratch = Path(temporary)
        commands = scratch / "os-tools"
        commands.mkdir()
        for name in TOOLS:
            source = shutil.which(name)
            if source:
                (commands / name).symlink_to(source)
        digest = "sha256sum" if shutil.which("sha256sum") else "shasum"
        (commands / digest).symlink_to(shutil.which(digest))
        # Hide site packages to exercise creation and relocation of the adapter's isolated environment.
        python_command = commands / "python3"
        python_command.write_text("#!/bin/sh\nexec " + shlex.quote(sys.executable) + " -S \"$@\"\n")
        python_command.chmod(0o755)
        home = scratch / "install with spaces and 'quotes'"
        bins = scratch / "commands"
        environment = dict(os.environ, PATH=str(commands), DOTNET_ROOT=str(scratch / "no-dotnet"),
                           DOTNET_MULTILEVEL_LOOKUP="0", GATE_HOME=str(home), GATE_BIN=str(bins),
                           GATE_LANGUAGES="python", GATE_ARCHIVE=str(archive),
                           GIT_CONFIG_GLOBAL=os.devnull, GIT_CONFIG_NOSYSTEM="1")
        for key in ("GATE_VERSION", "GATE_REF", "GATE_RELEASE_URL", "PYTHONPATH", "PYTHONHOME"):
            environment.pop(key, None)

        def run(*arguments, cwd=scratch, expected=0):
            result = subprocess.run(list(map(str, arguments)), cwd=cwd, env=environment,
                                    capture_output=True, text=True, timeout=180)
            assert result.returncode == expected, (arguments, result.returncode, result.stdout, result.stderr)
            return result.stdout

        run("sh", ROOT / "install.sh")
        environment["PATH"] = str(bins) + os.pathsep + str(commands)
        assert shutil.which("dotnet", path=environment["PATH"]) is None
        assert shutil.which("node", path=environment["PATH"]) is None
        gate = bins / "c-lean"
        version = Path(str(archive).removesuffix(".tar.gz") + ".version").read_text().strip()
        assert run(gate, "version").strip() == f"{version} spec 1.0"
        assert "--check" in run(gate, "update", "--help")
        run(gate, "update", expected=2)
        run(bins / "gate-python", "--version")
        assert not (bins / "gate-csharp").exists()
        assert not (home / ".dotnet").exists()

        project = scratch / "python-project"
        (project / "tests").mkdir(parents=True)
        (project / "app.py").write_text("def double(value: int) -> int:\n    return value + value\n")
        (project / "tests/test_app.py").write_text(
            "import unittest\nfrom app import double\n\nclass DoubleTests(unittest.TestCase):\n"
            "    def test_double(self):\n        self.assertEqual(double(3), 6)\n")
        run("git", "init", "-q", cwd=project)
        run("git", "config", "user.name", "Standalone Check", cwd=project)
        run("git", "config", "user.email", "standalone@example.invalid", cwd=project)
        run(gate, "init", "--root", project)
        config_path = project / "gate.yaml"
        config = yaml.safe_load(config_path.read_text())
        assert config["languages"] == ["python"], config
        assert config["require_human_approval"] is False, config
        assert "c-lean change approve" not in (project / "AGENTS.md").read_text()
        config["tests"]["commands"] = {"python": "gate-python unittest --start tests"}
        config_path.write_text(yaml.safe_dump(config, sort_keys=False))
        workflow = (project / ".github/workflows/gate.yml").read_text()
        assert 'languages: "python"' in workflow and "setup-dotnet" not in workflow
        run(gate, "doctor", "--root", project)
        run(gate, "check", "--file", "app.py", "--root", project)
        run("git", "add", ".", cwd=project)
        run("git", "commit", "-qm", "Initial Python project", cwd=project)
        run("git", "branch", "baseline", cwd=project)
        run(gate, "change", "new", "standalone", "--root", project)
        record_path = project / "changes/standalone.yaml"
        record = yaml.safe_load(record_path.read_text())
        record["actor"] = "Standalone smoke test"
        record["acceptance"] = ["The Python workflow runs without .NET installed"]
        record_path.write_text(yaml.safe_dump(record, sort_keys=False))
        run("git", "add", "changes/standalone.yaml", cwd=project)
        run("git", "commit", "-qm", "Propose standalone smoke change", cwd=project)
        run(gate, "check", "--base", "baseline", "--stage", "rules", "--root", project)
        # A non-implementer can still approve voluntarily.
        run(gate, "change", "approve", "standalone", "--root", project)
        run("git", "add", "changes/standalone.yaml", cwd=project)
        run("git", "commit", "-qm", "Approve standalone smoke change", cwd=project)
        (project / "app.py").write_text("def double(value: int) -> int:\n    return (value + value)\n")
        run("git", "add", "app.py", cwd=project)
        run("git", "commit", "-qm", "Exercise a Python change", cwd=project)
        run(gate, "check", "--base", "baseline", "--root", project)
        decisions = json.loads((project / ".gate/out/python/selection.json").read_text())
        assert decisions and all(decision["fullSuite"] for decision in decisions)

        count = 0
        for fixture in sorted((ROOT / "corpus/contract").iterdir()):
            if not (fixture / "expected.yaml").exists():
                continue
            expected = yaml.safe_load((fixture / "expected.yaml").read_text())
            output = run(gate, "check", "--offline", "--root", fixture, expected=expected["exit"])
            actual = {line.split()[1] for line in output.splitlines() if line.split()[:1] and line.split()[0] in ("block", "warn")}
            assert actual == set(expected["rules"]), (fixture.name, actual, expected)
            count += 1
        print(f"Standalone Python install, init, doctor, file/full checks and {count} core fixtures passed; no dotnet/node/npm on PATH")


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
