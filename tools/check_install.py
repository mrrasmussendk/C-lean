"""Installer regressions using tiny local archives and explicit toolchain sentinels."""
import hashlib
import os
import platform
import shutil
import subprocess
import tarfile
import tempfile
import time
import unittest
from concurrent.futures import ThreadPoolExecutor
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
        self.environment.pop("CI", None)
        self.environment.pop("GATE_AUTO_UPDATE", None)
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

    def test_node_adapters_build_once_and_install_independently(self):
        self.script(self.commands / "node", "exit 0")
        self.script(self.commands / "npm", f'echo "$*" >> "{self.root}/build"')
        for language in ("javascript", "typescript"):
            self.script(self.bundle / f"packages/{language}/bin/gate-{language}", "echo '0.1.0 spec 1.0'")
        self.pack()
        for languages in ("javascript", "javascript,typescript"):
            with self.subTest(languages=languages):
                self.environment["GATE_LANGUAGES"] = languages
                self.run_install()
                commands = Path(self.environment["GATE_BIN"])
                self.assertTrue((commands / "gate-javascript").exists())
                self.assertEqual("typescript" in languages, (commands / "gate-typescript").exists())
                self.assertEqual(["ci --silent", "run --silent build"], (self.root / "build").read_text().splitlines())
                (self.root / "build").unlink()
                self.assertFalse((self.root / "unexpected").exists())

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
    def install_latest(self, **settings):
        self.home = Path(self.environment["GATE_HOME"])
        self.bins = Path(self.environment["GATE_BIN"])
        self.latest = self.root / "mirror/latest/download"
        self.latest.mkdir(parents=True)
        self.manifest = self.latest / f"c-lean-{self.rid}.version"
        self.requests = self.root / "requests"
        self.environment.pop("GATE_ARCHIVE")
        self.environment.update(GATE_RELEASE_URL=str(self.root / "mirror"), **settings)
        self.script(self.commands / "curl", f'''
while [ "$1" != -o ]; do shift; done
echo "$4" >> "{self.requests}"
cp "$4" "$2"
''')
        shutil.copy(ROOT / "install.sh", self.native.parent / "update")
        self.publish("0.9.9", self.latest)
        self.run_install()
        self.requests.unlink()
        self.previous = self.active()
        self.stamp = self.previous / "core/native/last-check"

    def publish(self, version, directory=None):
        directory = directory or self.root / "mirror/download" / f"v{version}"
        directory.mkdir(parents=True, exist_ok=True)
        self.manifest.write_text(version + "\n")
        self.script(self.native, f"echo '{version} spec 1.0'")
        self.script(self.bundle / "packages/python/bin/gate-python", f"echo '{version} spec 1.0'")
        self.archive = directory / f"c-lean-{self.rid}.tar.gz"
        self.pack()

    def active(self):
        return Path((self.home / "current").read_text().strip())

    def update(self, mode="--update", expected=0):
        result = subprocess.run(["sh", self.active() / "core/native/update", mode],
                                env=self.environment, capture_output=True, text=True, timeout=20)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def invoke(self, *args, name="c-lean", **settings):
        result = subprocess.run([self.bins / name, *args], env=dict(self.environment, **settings),
                                capture_output=True, text=True, timeout=10)
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual("", result.stderr)
        return result.stdout.strip()

    def test_check_only_then_upgrade_preserves_install_settings_and_aliases(self):
        self.install_latest(GATE_AUTO_UPDATE="0")
        self.assertFalse(self.stamp.exists())
        self.publish("0.10.0")
        self.environment.update(GATE_HOME=str(self.root / "other"), GATE_BIN=str(self.root / "other"), GATE_LANGUAGES="csharp",
                                GATE_ARCHIVE="/unusable", GATE_RELEASE_URL="/unusable", GATE_VERSION="v0.1.0")
        self.assertIn("0.9.9 -> 0.10.0", self.update("--check"))
        self.assertEqual([str(self.manifest)], self.requests.read_text().splitlines())
        self.assertEqual(self.previous, self.active())
        self.assertIn("updated to 0.10.0", self.update())
        self.assertFalse((self.active() / "core/native/last-check").exists())
        for name in ("gate", "c-lean", "gate-python"):
            self.assertEqual("0.10.0 spec 1.0", self.invoke("--version", name=name))
        self.assertFalse((self.root / "unexpected").exists())
        self.manifest.write_text("0.9.9\n")
        self.assertIn("up to date", self.update())

    def test_automatic_upgrade_once_per_day_skips_ci_offline_and_help(self):
        self.install_latest()
        self.publish("0.10.0")
        self.invoke("doctor")
        self.stamp.write_text("2000-01-01\n")
        self.invoke("check", "--offline")
        self.invoke("doctor", CI="true")
        self.invoke("check", GATE_AUTO_UPDATE="0")
        self.invoke("update", "--help")
        self.invoke("hook")
        self.assertFalse(self.requests.exists())
        with ThreadPoolExecutor(max_workers=4) as pool:
            outputs = list(pool.map(lambda _: self.invoke("doctor"), range(4)))
        self.assertTrue(all(line in ("0.9.9 spec 1.0", "0.10.0 spec 1.0") for line in outputs))
        deadline = time.monotonic() + 10
        while self.active() == self.previous or (self.home / ".install-lock").is_symlink():
            self.assertLess(time.monotonic(), deadline, "background update did not finish")
            time.sleep(.05)
        self.assertEqual("0.10.0 spec 1.0", self.invoke("doctor"))
        self.assertEqual(3, len(self.requests.read_text().splitlines()))

    def test_failed_checks_and_invalid_upgrades_keep_working_release(self):
        self.install_latest()
        self.assertIn("up to date", self.update())
        for invalid in ("0.10.0-beta", "1.0", "1.0.0\n2.0.0", "x.y.z", ""):
            self.manifest.write_text(invalid)
            self.assertIn("invalid release version", self.update(expected=1))
        self.manifest.unlink()
        self.stamp.write_text("2000-01-01\n")
        self.assertIn("cannot check", self.update("--auto", expected=1))
        self.update("--auto")
        self.publish("0.10.0")
        self.archive.write_bytes(b"bad")
        self.assertIn("checksum mismatch", self.update(expected=1))
        self.script(self.native, "echo '0.9.9 spec 1.0'")
        self.pack()
        self.assertIn("does not match", self.update(expected=1))
        self.publish("0.10.0")
        self.script(self.bundle / "packages/python/bin/gate-python", "exit 1")
        self.pack()
        self.assertIn("cannot run", self.update(expected=1))
        self.assertEqual(self.previous, self.active())
        self.assertEqual("0.9.9 spec 1.0", self.invoke("version"))
        self.assertEqual([self.previous], list((self.home.resolve() / "releases").iterdir()))
        self.publish("0.10.0")
        self.assertIn("updated to 0.10.0", self.update())

    def test_pins_and_local_archives_never_enable_updater(self):
        self.install_latest()
        self.publish("0.10.0")
        self.environment["GATE_VERSION"] = "v0.10.0"
        self.run_install()
        self.assertFalse((self.active() / "core/native/update.conf").exists())
        self.environment.pop("GATE_VERSION")
        self.environment["GATE_ARCHIVE"] = str(self.archive)
        self.run_install()
        self.assertFalse((self.active() / "core/native/update.conf").exists())


if __name__ == "__main__":
    unittest.main()
