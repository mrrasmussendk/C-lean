"""The fixed parts: SlopCodeBench and its problems at known commits, and the images."""
import os
import subprocess
from pathlib import Path

import yaml

from .errors import BenchError

BENCH = Path(__file__).resolve().parents[1]
REPOSITORY = BENCH.parent
WORK = BENCH / ".work"
SOURCES = {
    "slop-code-bench": ("https://github.com/SprocketLab/slop-code-bench", "de70a479acce7b565d2d0c772f48d7c881c15510"),
    "scb-problems": ("https://github.com/gabeorlanski/scb-problems", "9cd9ca3a51c3d3e2a99d2488a25baf73a2204451"),
}
CLAUDE_CODE = "2.1.352"
IMAGE_SOURCES = ["core", "spec", "packages/python", "bench/container"]
BASE_IMAGE = "ghcr.io/astral-sh/uv:python3.12-trixie-slim"


def output(command, directory=REPOSITORY):
    result = subprocess.run(command, cwd=directory, capture_output=True, text=True, check=False)
    if result.returncode != 0:
        raise BenchError(f"`{' '.join(command)}` failed: {result.stderr.strip()[-600:]}")
    return result.stdout.strip()


def base_image():
    """Behind a proxy that rewrites TLS, name an image here that already trusts it."""
    return os.environ.get("BENCH_BASE_IMAGE", BASE_IMAGE)


def fetch(name):
    address, commit = SOURCES[name]
    directory = WORK / name
    if not (directory / ".git").exists():
        directory.mkdir(parents=True, exist_ok=True)
        output(["git", "init", "-q"], directory)
        output(["git", "remote", "add", "origin", address], directory)
    if subprocess.run(["git", "rev-parse", "-q", "--verify", "HEAD"], cwd=directory, capture_output=True, text=True, check=False).stdout.strip() != commit:
        print(f"Fetching {name}", flush=True)
        output(["git", "fetch", "-q", "--depth", "1", "origin", commit], directory)
        output(["git", "checkout", "-q", "--detach", commit], directory)
    return directory


def version():
    """The commit under test. The images are built from it, not from the files on disk."""
    changed = output(["git", "status", "--porcelain", "--", *IMAGE_SOURCES])
    if changed:
        raise BenchError(f"commit these files first, so that a result names what was measured:\n{changed}")
    return output(["git", "log", "-1", "--format=%h", "--abbrev=10", "--", *IMAGE_SOURCES])


def tools_image():
    name = f"c-lean-bench:{version()}"
    if subprocess.run(["docker", "image", "inspect", name], capture_output=True, check=False).returncode == 0:
        return name
    print(f"Building {name}", flush=True)
    archive = subprocess.Popen(["git", "archive", "HEAD", "--", *IMAGE_SOURCES], cwd=REPOSITORY, stdout=subprocess.PIPE)
    build = subprocess.run(["docker", "build", "-t", name, "--build-arg", f"BASE={base_image()}", "-f", "bench/container/Dockerfile", "-"],
                           stdin=archive.stdout, check=False)
    if build.returncode != 0 or archive.wait() != 0:
        raise BenchError("the tools image did not build; the reason is above.")
    return name


def docker():
    if subprocess.run(["docker", "info"], capture_output=True, check=False).returncode != 0:
        raise BenchError("Docker does not answer. Start Docker Desktop and run this again.")


def slop_code(arguments, variables=None, quiet=False):
    """Runs SlopCodeBench's own command line and returns its exit code."""
    known = os.environ | {"SCBENCH_PROBLEMS_PATH": str(WORK / "scb-problems")} | (variables or {})
    known.pop("PYTHONPATH", None)
    return subprocess.run(["uv", "run", "--quiet", "slop-code", *arguments], cwd=WORK / "slop-code-bench", env=known,
                          capture_output=quiet, check=False).returncode


def environment(directory, ledger):
    """SlopCodeBench's Python environment, with the ledger mounted. Named after the commit, because it caches images by name."""
    standard = yaml.safe_load((WORK / "slop-code-bench/configs/environments/docker-python3.12-uv.yaml").read_text())
    standard["name"] = f"c-lean-{version()}"
    standard["docker"] |= {"image": base_image(), "extra_mounts": {str(ledger): {"bind": "/bench-ledger", "mode": "rw"}}}
    standard["snapshot"] = {"ignore_globs": ["*.pyc", "__pycache__/*", "venv/*", ".venv/*", "tests/*", ".ruff_cache/*", ".pytest_cache/*",
                                             ".mypy_cache/*", ".claude/*", "node_modules/*", ".git/*"]}
    path = directory / "environment.yaml"
    path.write_text(yaml.safe_dump(standard, sort_keys=False))
    return path


def agent(directory, arm, base_url=None):
    """One arm. The arms differ in BENCH_ARM only; the wrapper in the container does the rest."""
    template = directory / "agent.docker.j2"
    template.write_text((BENCH / "container/agent.docker.j2").read_text().replace("TOOLS_IMAGE", tools_image()))
    config = {
        "type": "claude_code", "binary": "bench-agent", "version": CLAUDE_CODE, "permission_mode": "bypassPermissions",
        "docker_template": str(template), "env": {"BENCH_ARM": arm} | ({"IS_SANDBOX": "1"} if os.getuid() == 0 else {}),
        # No limit on turns: a layer that sends the agent back needs more of them. Money is the limit, and it is the same for all.
        # No retries: a second try would start from the first one's half-finished files. Running the command again starts the checkpoint afresh.
        "cost_limits": {"cost_limit": 0, "step_limit": 0, "net_cost_limit": 0, "max_retries": 0},
    } | ({"base_url": base_url} if base_url else {})
    path = directory / f"agent-{arm}.yaml"
    path.write_text(yaml.safe_dump(config, sort_keys=False))
    return path


def everything():
    docker()
    for name in SOURCES:
        fetch(name)
    tools_image()
    scratch = WORK / "images"
    (scratch / "ledger").mkdir(parents=True, exist_ok=True)
    print("Building SlopCodeBench's images. The first time takes 5 to 15 minutes.", flush=True)
    path = environment(scratch, scratch / "ledger")
    for step in (["docker", "build-base", str(path)], ["docker", "build-agent", str(agent(scratch, "bare")), str(path)]):
        if slop_code(step) != 0:
            raise BenchError(f"`slop-code {' '.join(step[:2])}` failed; the reason is above.")
    print("Ready. Next: bench/bench selftest")
