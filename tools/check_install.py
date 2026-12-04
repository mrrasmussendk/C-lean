"""Installer regressions using tiny local archives and explicit toolchain sentinels."""
import hashlib
import os
import platform
import shutil
import subprocess
import tarfile
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


class InstallerChecks(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="c-lean-installer-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name)
        self.commands = self.root / "tools"
        self.commands.mkdir()
        self.bundle = self.root / "c-lean"
        self.native = self.bundle / "core/native/gate"
        self.native.parent.mkdir(parents=True)
        self.script(self.native, "echo '0.1.0 spec 1.0'")
        (self.bundle / "core/bin").mkdir()
        shutil.copy(ROOT / "core/bin/gate", self.bundle / "core/bin/gate")
        self.rid = ("osx" if platform.system() == "Darwin" else "linux") + ("-arm64" if platform.machine() in ("arm64", "aarch64") else "-x64")
        (self.bundle / "runtime-id").write_text(self.rid + "\n")
        self.script(self.bundle / "packages/python/bin/gate-python", "echo '0.1.0 spec 1.0'")
        self.script(self.commands / "python3", "exit 0")
        for name in ("dotnet", "node", "npm", "curl", "wget"):
            self.script(self.commands / name, f"echo {name} >> '{self.root}/unexpected'\nexit 99")
        self.environment = dict(os.environ, PATH=str(self.commands) + ":/usr/bin:/bin", GATE_LANGUAGES="python",
                                GATE_HOME=str(self.root / "home with 'quotes'"), GATE_BIN=str(self.root / "bin"))
        self.environment.pop("GATE_VERSION", None)
        self.environment.pop("GATE_REF", None)
        self.environment.pop("GATE_RELEASE_URL", None)
        self.archive = self.root / "release.tar.gz"
        self.environment["GATE_ARCHIVE"] = str(self.archive)
        self.pack()

    def script(self, path, body):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text("#!/bin/sh\n" + body + "\n")
        path.chmod(0o755)

    def pack(self):
        with tarfile.open(self.archive, "w:gz") as archive:
            archive.add(self.bundle, arcname="c-lean")
        checksum = hashlib.sha256(self.archive.read_bytes()).hexdigest()
        Path(str(self.archive) + ".sha256").write_text(checksum + "  release.tar.gz\n")

    def run_install(self, expected=0):
        result = subprocess.run(["sh", str(ROOT / "install.sh")], env=self.environment,
                                capture_output=True, text=True, timeout=20)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def test_python_only_never_calls_unrelated_toolchains_and_quotes_paths(self):
        self.run_install()
        self.assertFalse((self.root / "unexpected").exists())
        command = Path(self.environment["GATE_BIN"]) / "c-lean"
        result = subprocess.run([str(command), "version"], env=self.environment, capture_output=True, text=True)
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("spec 1.0", result.stdout)
        self.assertFalse((command.parent / "gate-csharp").exists())

    def test_core_only_install_needs_no_language_toolchain(self):
        self.environment["GATE_LANGUAGES"] = "none"
        self.script(self.commands / "python3", "exit 99")
        self.run_install()
        self.assertFalse((self.root / "unexpected").exists())
        self.assertFalse((Path(self.environment["GATE_BIN"]) / "gate-python").exists())

    def test_checksum_failure_preserves_existing_command(self):
        self.run_install()
        command = Path(self.environment["GATE_BIN"]) / "c-lean"
        before = command.read_bytes()
        self.archive.write_bytes(self.archive.read_bytes() + b"corrupt")
        self.assertIn("checksum mismatch", self.run_install(1))
        self.assertEqual(before, command.read_bytes())

    def test_wrong_platform_rejected(self):
        (self.bundle / "runtime-id").write_text("unsupported-platform\n")
        self.pack()
        self.assertIn("does not target", self.run_install(1))

    def test_missing_release_never_falls_back_to_sdk_download(self):
        del self.environment["GATE_ARCHIVE"]
        self.assertIn("No .NET SDK will be downloaded", self.run_install(1))
        self.assertEqual("curl\n", (self.root / "unexpected").read_text())

    def test_invalid_language_and_old_python_rejected(self):
        self.environment["GATE_LANGUAGES"] = "unknown"
        self.assertIn("unknown language", self.run_install(1))
        self.environment["GATE_LANGUAGES"] = "python"
        self.script(self.commands / "python3", "exit 1")
        self.assertIn("Python 3.13", self.run_install(1))

    def test_broken_adapter_does_not_replace_working_installation(self):
        self.run_install()
        command = Path(self.environment["GATE_BIN"]) / "c-lean"
        before = command.read_bytes()
        self.script(self.bundle / "packages/python/bin/gate-python", "exit 9")
        self.pack()
        self.assertIn("cannot run", self.run_install(1))
        self.assertEqual(before, command.read_bytes())



if __name__ == "__main__":
    unittest.main()
