"""What each arm puts around Claude Code. Every arm starts from the same git repository; `bare` adds nothing."""
import ast
import json
import re
import shutil
import subprocess
from pathlib import Path

TOOLS = Path("/opt/bench")
C_LEAN = str(TOOLS / "bin/c-lean")
SEED = "bench_seed.py"
FILES = ("gate.yaml", "architecture.yaml", "gate.lock", ".c-leanignore", "CLAUDE.md", "AGENTS.md")
DIRECTORIES = (".claude", ".opencode", ".gate", ".github", "changes", "conflicts")

HOW_TO_WORK = """## Clean code gate

This repository is checked by `c-lean`. Write to the declared rules from the first line.

- A file is checked after each edit you make with your edit tool, and the findings come back to you. A file you write any
  other way, such as through the shell, is not: run `c-lean check --file <path>` on it. Fix the code, not the check.
- When you finish, every file you changed is checked, and you are sent back while findings are left.
- Never edit `gate.yaml`, `architecture.yaml`, `CLAUDE.md`, `.claude/` or `.gate/`; a human owns them.
- Never suppress, disable or route around a rule.
- If a rule and the task cannot both be satisfied, or a finding survives 3 edits, run
  `c-lean conflict "<why>" --rule <ID> --file <path>` and carry on. It covers that rule in that file only.
- Deliver all of the task; do not shrink it to make the rules easier to pass.

`c-lean explain <rule>` prints a rule's definition and how to fix it.

"""
PROMPT = """## Code rules

Write to these rules from the first line, and check your work against them before you finish. Deliver all of the task; do
not shrink it to make the rules easier to follow.

"""
LINTER = """## Linting

This repository is linted with Ruff. A Python file is linted after each edit you make with your edit tool, and the findings
come back to you. When you finish, every Python file you changed is linted, and you are sent back while findings are left.
Fix the code; do not add `noqa` comments or change the configuration. The limits: 30 statements and complexity 15 per
function, 4 parameters, 3 nested blocks, no boolean positional parameters, no unexplained numbers, no commented-out code.
Deliver all of the task; do not shrink it to make the linter easier to pass.
"""


def hooks(command):
    call = [{"type": "command", "command": command}]
    return {"hooks": {"PostToolUse": [{"matcher": "Edit|Write|MultiEdit", "hooks": call}], "Stop": [{"hooks": call}]}}


def rules_table(instructions):
    """The generated table of rules, without the hardening rules, which are about working in a team's repository."""
    table = re.search(r"### Rules\n.*?(?=### )", instructions, re.DOTALL)
    if table is None:
        raise RuntimeError("`c-lean instructions` no longer writes a section called Rules. Update bench/container/layers.py.")
    return "".join(line for line in table.group().splitlines(keepends=True) if not line.startswith("| HD"))


def unreadable(root):
    """Python files that do not parse. Some problems ship them as data, and a single one makes C-Lean's adapter give up on the project."""
    broken = []
    for path in sorted(root.rglob("*.py")):
        name = path.relative_to(root)
        if name.parts[0] in (".venv", "venv"):
            continue
        try:
            ast.parse(path.read_bytes())
        except (SyntaxError, ValueError):
            broken.append(name.as_posix())
    return broken


def initialize(root):
    """A repository as `c-lean init` sets it up, for a project that is still empty."""
    (root / SEED).write_text("")
    subprocess.run([C_LEAN, "init"], cwd=root, check=True, capture_output=True)
    (root / SEED).unlink()
    shutil.copy(TOOLS / "architecture.yaml", root / "architecture.yaml")
    subprocess.run([C_LEAN, "instructions"], cwd=root, check=True, capture_output=True)


def install_bare(root):
    """Claude Code as it comes."""


def install_prompt(root):
    initialize(root)
    table = rules_table((root / "CLAUDE.md").read_text())
    remove(root)
    (root / "CLAUDE.md").write_text(PROMPT + table)


def install_linter(root):
    (root / ".claude").mkdir(exist_ok=True)
    (root / ".claude/settings.json").write_text(json.dumps(hooks("/opt/bench/bin/bench-linter"), indent=2))
    (root / "CLAUDE.md").write_text(LINTER)


def install_c_lean(root):
    initialize(root)
    with (root / ".c-leanignore").open("a") as ignored:
        ignored.write("".join(f"{name}\n" for name in unreadable(root)))
    (root / "CLAUDE.md").write_text(HOW_TO_WORK + rules_table((root / "CLAUDE.md").read_text()))


def install_c_lean_run(root):
    """The text of the prompt arm and no hooks: what differs from that arm is the loop alone."""
    initialize(root)
    with (root / ".c-leanignore").open("a") as ignored:
        ignored.write("".join(f"{name}\n" for name in unreadable(root)))
    table = rules_table((root / "CLAUDE.md").read_text())
    for name in (".claude", ".opencode"):
        shutil.rmtree(root / name, ignore_errors=True)
    (root / "CLAUDE.md").write_text(PROMPT + table)


INSTALL = {"c-lean-run": install_c_lean_run, "bare": install_bare, "prompt": install_prompt, "linter": install_linter, "c-lean": install_c_lean}


HOOK = {"linter": "/opt/bench/bin/bench-linter", "c-lean": C_LEAN}
PROBE = "bench_probe.py"
BAD = "def label(on: bool, a: int, b: int, c: int, d: int) -> str:\n    if on:\n        return str(a + b + c + d)\n    return 'off'\n"
CAUGHT = 2


def broken(arm, root):
    """Why the arm's hook does not catch a file that breaks its rules, or empty. Hooks fail open, so a broken layer looks like a quiet one."""
    if arm not in HOOK:
        return ""
    path = root / PROBE
    path.write_text(BAD)
    results = [subprocess.run([HOOK[arm], *(["hook"] if arm == "c-lean" else [])], cwd=root, capture_output=True, text=True, check=False,
                              input=json.dumps({"hook_event_name": name, "cwd": str(root), "session_id": "probe", "tool_name": "Write",
                                                "tool_input": {"file_path": str(path)}})) for name in ("PostToolUse", "Stop")]
    path.unlink()
    for trace in (".gate/log", ".gate/edit"):
        shutil.rmtree(root / trace, ignore_errors=True)
    for trace in (".claude/linter.jsonl", ".claude/finish.json", ".claude/failures"):
        (root / trace).unlink(missing_ok=True)
    return "\n".join(result.stderr[-300:] or "it found nothing" for result in results if result.returncode != CAUGHT)


def remove_plan(root):
    """The checks of the c-lean-run arm, when they cannot be used and before the code is handed in."""
    for path in (root / "changes", *root.glob("checks/task-*")):
        shutil.rmtree(path, ignore_errors=True)


def remove(root):
    """Takes the layer out again, so that every arm hands in only what the agent wrote."""
    for name in FILES:
        (root / name).unlink(missing_ok=True)
    for name in DIRECTORIES:
        shutil.rmtree(root / name, ignore_errors=True)
    remove_plan(root)
    if (root / "checks").is_dir() and not any((root / "checks").iterdir()):
        (root / "checks").rmdir()


def checks(root):
    """What the layer's own checks saw, one object per check."""
    lines = []
    for log in (root / ".gate/log/checks.jsonl", root / ".claude/linter.jsonl"):
        if log.exists():
            lines += [json.loads(line) for line in log.read_text().splitlines()]
    return lines


def failures(root):
    """How often a hook failed itself. The agent is not held up then, so nothing was checked."""
    logs = [root / ".gate/log/failures", root / ".claude/failures"]
    return sum(len(log.read_text().splitlines()) for log in logs if log.exists())


def conflicts(root):
    return sorted(path.read_text() for path in root.glob("conflicts/*.yaml"))
