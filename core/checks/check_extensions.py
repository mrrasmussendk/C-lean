"""An independently configured language adapter participates without modifying the core."""

import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / 'core/bin/gate'
FIXTURE = REPOSITORY / 'corpus/contract/fitness-holds'


class ExtensionChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix='extension-check-')
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        shutil.copytree(FIXTURE, self.root, dirs_exist_ok=True)
        config = self.root / 'gate.yaml'
        self.original = config.read_text()
        for directory in ('out', 'base'):
            shutil.copytree(self.root / f'.gate/{directory}/python', self.root / f'.gate/{directory}/example')
        adapter = self.root / 'tools/example-adapter'
        adapter.write_text('''#!/bin/sh
if [ "$1" = --version ]; then echo '0.1.0 spec 1.0'; exit 0; fi
while [ "$#" -gt 0 ]; do
  case "$1" in --root) root="$2"; shift;; --out) out="$2"; shift;; esac
  shift
done
mkdir -p "$out"
cp "$root/.gate/out/example/"* "$out/"
echo used > "$root/adapter-ran"
''')
        adapter.chmod(0o755)
        self.configure('extensions: [.example]')
        (self.root / 'app/code.example').write_text('external source\n')

    def configure(self, extensions):
        (self.root / 'gate.yaml').write_text(self.original.replace('- python', '- example') +
            '\npackages:\n  example:\n    command: tools/example-adapter\n    ' + extensions + '\n')

    def run_gate(self, *args):
        return subprocess.run([str(GATE), *args, '--root', str(self.root)], capture_output=True, text=True, timeout=20)

    def test_adapter_loads_saved_outputs_and_runs_for_edited_files(self):
        result = self.run_gate('check', '--offline', '--stage', 'fitness')
        self.assertEqual(0, result.returncode, result.stderr)
        result = self.run_gate('check', '--file', 'app/code.example')
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertTrue((self.root / 'adapter-ran').exists())
        result = self.run_gate('doctor')
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn('gate-example 0.1.0 spec 1.0', result.stdout)

    def test_unknown_language_requires_explicit_adapter(self):
        (self.root / 'gate.yaml').write_text(self.original.replace('- python', '- example'))
        result = self.run_gate('check', '--offline')
        self.assertEqual(2, result.returncode)
        self.assertIn('packages.example.command', result.stderr)

    def test_invalid_or_ambiguous_suffixes_are_rejected(self):
        for value in ('[example]', '[]', '{}', '[.example, {}]', ''):
            with self.subTest(value=value):
                self.configure('extensions: ' + value)
                self.assertEqual(2, self.run_gate('check', '--offline').returncode)
        self.configure('extensions: [.py]')
        config = self.root / 'gate.yaml'
        config.write_text(config.read_text().replace('- example', '- example\n- python'))
        result = self.run_gate('check', '--offline')
        self.assertEqual(2, result.returncode)
        self.assertIn('more than one enabled language', result.stderr)


if __name__ == '__main__':
    unittest.main()
