"""The linter arm's hook. It holds the agent up exactly as C-Lean's does, so that the two arms differ only in what they check."""
import hashlib
import json
import subprocess
import sys
import time
from pathlib import Path

RUFF = ["/opt/bench/python/bin/ruff", "check", "--config", "/opt/bench/ruff.toml", "--ignore-noqa", "--no-cache", "--output-format"]
FEEDBACK = 2
ATTEMPTS = 5
REPEATS = 2


def lint(root, files):
    if not files:
        return []
    found = json.loads(subprocess.run([*RUFF, "json", *files], cwd=root, capture_output=True, text=True, check=False).stdout or "[]")
    return [f"{Path(each['filename']).relative_to(root)}:{each['location']['row']}: {each['code'] or 'syntax'}: {each['message']}" for each in found]


def changed(root):
    names = []
    for command in (["diff", "--name-only", "--diff-filter=d", "origin/main"], ["ls-files", "--others", "--exclude-standard"]):
        names += subprocess.run(["git", *command], cwd=root, capture_output=True, text=True, check=True).stdout.splitlines()
    return sorted({name for name in names if name.endswith(".py")})


def finish_state(path, event, findings):
    """The attempt number and how often in a row the same findings came back."""
    before = json.loads(path.read_text()) if event.get("stop_hook_active") and path.exists() else {"attempt": 0, "repeats": 0, "seen": ""}
    seen = hashlib.sha256("\n".join(sorted(findings)).encode()).hexdigest()
    same = before["attempt"] > 0 and before["seen"] == seen
    state = {"attempt": before["attempt"] + 1, "repeats": before["repeats"] + 1 if same else 0, "seen": seen}
    path.write_text(json.dumps(state))
    return state


def log(root, **entry):
    with (root / ".claude/linter.jsonl").open("a") as lines:
        lines.write(json.dumps(entry) + "\n")


def tell(heading, findings):
    print("\n".join([heading, *findings]), file=sys.stderr)
    return FEEDBACK


def finish(root, event):
    started = time.monotonic()
    findings = lint(root, changed(root))
    state = finish_state(root / ".claude/finish.json", event, findings)
    released = bool(findings) and (state["attempt"] > ATTEMPTS or state["repeats"] >= REPEATS)
    log(root, mode="finish", seconds=time.monotonic() - started, exit=int(bool(findings)), attempt=state["attempt"], released=released)
    return tell("Ruff: the files you changed have findings. Fix them before you finish:", findings) if findings and not released else 0


def edited(root, event):
    file = event.get("tool_input", {}).get("file_path", "")
    if not file.endswith(".py") or not Path(file).is_relative_to(root):
        return 0
    started = time.monotonic()
    findings = lint(root, [file])
    log(root, mode="file", seconds=time.monotonic() - started, exit=int(bool(findings)), attempt=1, released=False)
    return tell("Ruff: the file you just edited has findings. Fix them now, before editing anything else:", findings) if findings else 0


def main():
    event = json.load(sys.stdin)
    root = Path("/workspace")
    return finish(root, event) if event["hook_event_name"] == "Stop" else edited(root, event)


if __name__ == "__main__":
    sys.exit(main())
