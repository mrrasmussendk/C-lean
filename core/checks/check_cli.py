"""CLI help, parsing and extension dispatch. Run after building the core."""

import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / 'core/bin/gate'
FIXTURE = REPOSITORY / 'corpus/contract/fitness-holds'


class CliChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix='cli-check-')
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name) / 'repository with spaces'
        shutil.copytree(FIXTURE, self.root)

    def run_gate(self, *args):
        return subprocess.run([str(GATE), *args, '--root', str(self.root)], capture_output=True, text=True, timeout=20)

    def test_scoped_help_and_groups_do_not_execute_commands(self):
        for args, expected in ((('check', '--help'), '--stage'), (('help', 'fitness', 'new'), '<ID>'),
                               (('change',), 'change approve'), (('rule', '-h'), 'rule new')):
            with self.subTest(args=args):
                result = self.run_gate(*args)
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertIn(expected, result.stdout)
        self.assertFalse((self.root / '.gate/fitness/NEW.yaml').exists())
        result = self.run_gate('fitness', 'new', 'NEW', '--help')
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertFalse((self.root / '.gate/fitness/NEW.yaml').exists())

    def test_invalid_input_fails_before_mutation(self):
        for args in (('fitness', 'new', 'NEW', '--typo'), ('fitness', 'new'),
                     ('fitness', 'new', 'NEW', 'EXTRA'), ('fitness', '--stage', 'fitness'),
                     ('check', '--base'), ('check', '--offline=true'), ('check', '--stage', '--offline'),
                     ('check', '--file', 'app/orders.py', '--offline'), ('chek',), ('help', 'missing')):
            with self.subTest(args=args):
                result = self.run_gate(*args)
                self.assertEqual(2, result.returncode, result.stdout + result.stderr)
                self.assertTrue(result.stderr.strip())
                self.assertNotIn('Unhandled exception', result.stderr)
                self.assertFalse((self.root / '.gate/fitness/NEW.yaml').exists())

    def test_equals_options_and_options_before_command(self):
        result = subprocess.run([str(GATE), f'--root={self.root}', '--offline', 'check', '--stage=fitness'],
                                capture_output=True, text=True, timeout=20)
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn('APP-LINES', result.stdout)

    def test_only_registered_rules_can_be_overridden(self):
        config = self.root / 'gate.yaml'
        original = config.read_text()
        for rule in ('C1.record', 'C3.edge', 'C4.failing', 'C6', 'SZ99', 'APP-LINES'):
            with self.subTest(rule=rule):
                config.write_text(original.replace('rules: {}', f'rules:\n  {rule}: {{severity: off}}'))
                result = self.run_gate('check', '--offline')
                self.assertEqual(2, result.returncode, result.stdout)
                self.assertIn(f'rules.{rule}', result.stderr)

    def test_registered_rule_opt_out_still_filters_findings(self):
        rules = self.root / '.gate/rules'
        rules.mkdir()
        (rules / 'NO-TODO.yaml').write_text(
            'id: NO-TODO\ndefinition: Resolve TODOs\nseverity: block\nfiles: ["**"]\npattern: TODO\nmessage: Fix it\n')
        # This fixture declares lines 10 through 20 as changed.
        (self.root / 'app/orders.py').write_text('\n' * 9 + '# TODO\n')
        shutil.copyfile(REPOSITORY / 'corpus/contract/native-blocking-finding/.gate/out/python/findings.sarif',
                        self.root / '.gate/out/python/findings.sarif')
        result = self.run_gate('check', '--offline', '--stage', 'rules')
        self.assertEqual(1, result.returncode, result.stderr)
        self.assertIn('block SZ01', result.stdout)
        self.assertIn('block NO-TODO', result.stdout)
        config = self.root / 'gate.yaml'
        config.write_text(config.read_text().replace(
            'rules: {}', 'rules:\n  SZ01: {severity: off}\n  NO-TODO: {severity: off}'))
        result = self.run_gate('check', '--offline', '--stage', 'rules')
        self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_custom_commands_only_run_in_their_stage(self):
        rules = self.root / '.gate/rules'
        rules.mkdir()
        (rules / 'NEW-RULE.yaml').write_text('id: NEW-RULE\ndefinition: Probe\nseverity: block\nfiles: ["**"]\ncommand: tools/new-rule\n')
        script = self.root / 'tools/new-rule'
        script.write_text('#!/bin/sh\necho ran > rule-ran\necho invalid\n')
        script.chmod(0o755)
        for stage in ('fitness', 'delta', 'tests', 'trace', 'judge'):
            result = self.run_gate('check', '--offline', '--stage', stage)
            self.assertEqual(0, result.returncode, result.stderr)
            self.assertFalse((self.root / 'rule-ran').exists())
        result = self.run_gate('check', '--offline', '--stage', 'rules')
        self.assertEqual(2, result.returncode)
        self.assertTrue((self.root / 'rule-ran').exists())

    def test_extension_ids_are_unique_across_types(self):
        result = self.run_gate('rule', 'new', 'APP-LINES')
        self.assertEqual(2, result.returncode)
        self.assertFalse((self.root / '.gate/rules/APP-LINES.yaml').exists())
        self.assertEqual(0, self.run_gate('rule', 'new', 'OTHER').returncode)
        self.assertEqual(2, self.run_gate('fitness', 'new', 'OTHER').returncode)
        self.assertFalse((self.root / '.gate/fitness/OTHER.yaml').exists())
        (self.root / '.gate/rules/APP-LINES.yaml').write_text(
            'id: APP-LINES\ndefinition: Collision\nseverity: off\nfiles: ["**"]\npattern: TODO\nmessage: TODO\n')
        for stage in ('rules', 'fitness'):
            self.assertEqual(2, self.run_gate('check', '--offline', '--stage', stage).returncode)

    def test_scaffold_registers_without_core_edits(self):
        result = self.run_gate('fitness', 'new', 'NEW-METRIC')
        self.assertEqual(0, result.returncode, result.stderr)
        path = self.root / '.gate/fitness/NEW-METRIC.yaml'
        path.write_text('id: NEW-METRIC\ndefinition: External metric\nseverity: block\ncommand: tools/app-lines\nmax: 10\n')
        result = self.run_gate('fitness')
        self.assertEqual(1, result.returncode, result.stderr)
        self.assertIn('block NEW-METRIC', result.stdout)
        self.assertIn('External metric', self.run_gate('explain', 'NEW-METRIC').stdout)


if __name__ == '__main__':
    unittest.main()
