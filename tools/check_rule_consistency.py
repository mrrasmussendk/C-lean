"""Check policy/documentation drift. Run with PyYAML after building the core."""

import re
import subprocess
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[1]
GATE = ROOT / 'core/bin/gate'


def main():
    rules = yaml.safe_load((ROOT / 'spec/rules.yaml').read_text())['rules']
    specification = (ROOT / 'spec/spec.md').read_text()
    interactions = (ROOT / 'spec/rule-interactions.md').read_text()
    rows = {cells[0]: cells[1:] for line in specification.splitlines()
            if re.match(r'^\| [A-Z]{2}\d{2} \|', line)
            for cells in [[cell.strip() for cell in line.strip('|').split('|')]]}
    failures = []
    for rule, policy in rules.items():
        row = rows.get(rule, [])
        if not row or row[0] != policy['definition']:
            failures.append(f'{rule}: specification table differs from rules.yaml')
        if not re.search(r'^\| [^|]*\b' + rule + r'\b[^|]*\|', interactions, re.M):
            failures.append(f'{rule}: missing from interaction review')
        result = subprocess.run([str(GATE), 'explain', rule], capture_output=True, text=True, timeout=15)
        lines = result.stdout.splitlines()
        if result.returncode or not lines or lines[0] != f"{rule}: {policy['definition']}":
            failures.append(f'{rule}: core explanation differs from rules.yaml')
        instruction = policy.get('instruction', '').replace('{limit}', str(policy.get('limit', '')))
        if not instruction or f'do: {instruction}' not in lines:
            failures.append(f'{rule}: core instruction differs from rules.yaml')
        if ('{limit}' in policy.get('instruction', '')) != ('limit' in policy):
            failures.append(f'{rule}: the instruction must state the limit exactly when the rule has one')
        if len(row) < 3 or not row[2].startswith(policy['severity']):
            failures.append(f'{rule}: specification severity differs from rules.yaml')
        if 'limit' in policy and (len(row) < 2 or not row[1].startswith(str(policy['limit']))):
            failures.append(f'{rule}: specification default differs from rules.yaml')
        locations = [ROOT / f'core/src/Gate/Rules/{rule}.cs'] if policy['owner'] == 'core' else [
            ROOT / f'packages/{language}/{folder}/{rule}.{suffix}'
            for language, folder, suffix in (('csharp', 'src/Gate.CSharp/rules', 'cs'),
                ('typescript', 'src/rules', 'ts'), ('python', 'gate_python/rules', 'py'))
            if language in policy.get('languages', [language])]
        for path in locations:
            if not path.exists() or f"{rule}: {policy['definition']}" not in '\n'.join(path.read_text().splitlines()[:3]):
                failures.append(f'{path.relative_to(ROOT)}: header differs from rules.yaml')
        expected = f"severity: {policy['severity']}"
        if len(lines) < 2 or expected not in lines[1]:
            failures.append(f'{rule}: core default severity differs from rules.yaml')
        limit = re.search(r'^default: (\d+)', lines[1]) if len(lines) > 1 else None
        if 'limit' in policy and (limit is None or int(limit[1]) != policy['limit']):
            failures.append(f'{rule}: core default limit differs from rules.yaml')
        if 'limit' not in policy and (len(lines) < 2 or not lines[1].startswith('default: on,')):
            failures.append(f'{rule}: unrecorded core default limit')
    if set(rows) != set(rules):
        failures.append('specification rule IDs differ from rules.yaml')
    for suite in (ROOT / 'corpus/cases').glob('*.yaml'):
        for case in yaml.safe_load(suite.read_text())['cases']:
            for rule in case.get('rules', []):
                if rule not in rules:
                    failures.append(f'{suite.name}/{case["id"]}: unknown joint rule {rule}')
    help_result = subprocess.run([str(GATE), 'help'], capture_output=True, text=True, timeout=15)
    commands = re.findall(r'^  ([a-z]+(?: [a-z]+)?)\s{2,}', help_result.stdout, re.M)
    reference = (ROOT / 'docs/cli.md').read_text()
    if help_result.returncode or not commands or len(commands) != len(set(commands)):
        failures.append('CLI command catalogue is empty or contains duplicates')
    for command in commands:
        if not re.search(r'^\| `' + re.escape(command) + r'(?:`| <)', reference, re.M):
            failures.append(f'{command}: missing from CLI reference')
    for failure in failures:
        print(failure)
    print(f'{len(rules)} rule definitions/defaults and {len(commands)} CLI entries checked; {len(failures)} problems')
    return bool(failures)


if __name__ == '__main__':
    raise SystemExit(main())
