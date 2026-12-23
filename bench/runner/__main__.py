"""bench/bench: run C-Lean, as hooks and as a loop, against a bare Claude Code, a prompt and a linter on SlopCodeBench."""
import argparse
import os
import sys

from . import audit, plan, report, run, selftest, setup
from .errors import BenchError

ARMS = ("bare", "prompt", "linter", "c-lean", "c-lean-run")


def parser():
    top = argparse.ArgumentParser(prog="bench/bench", description=__doc__)
    commands = top.add_subparsers(dest="command", required=True)
    commands.add_parser("setup", help="Fetch SlopCodeBench and build the images. Needs no key.")
    commands.add_parser("selftest", help="Run the real Claude Code against a scripted model. Needs no key and costs nothing.")
    start = commands.add_parser("run", help="Run the arms. Run the same command again to go on after an interruption.")
    start.add_argument("--problems", choices=("pilot", "tuning", "held_out"), default="pilot", help="A list in bench/problems.yaml (default: pilot).")
    start.add_argument("--arms", nargs="+", choices=ARMS, default=list(ARMS))
    start.add_argument("--repeats", type=int, default=1, help="Runs per arm and problem (default: 1).")
    start.add_argument("--cap", type=float, default=25.0, metavar="USD", help="Most to spend in this result directory, ever (default: 25).")
    start.add_argument("--model", default="anthropic/sonnet-5", help="A model SlopCodeBench knows (default: anthropic/sonnet-5).")
    start.add_argument("--thinking", choices=("none", "low", "medium", "high"), default="medium")
    start.add_argument("--name", help="Result directory under bench/results (default: the problem list).")
    score = commands.add_parser("score", help="Run the hidden tests and quality metrics, then write the report. Needs no key.")
    score.add_argument("name", nargs="?", default="pilot")
    violations = commands.add_parser("violations", help="Count the C-Lean rules that each arm's finished code still breaks. Needs no key.")
    violations.add_argument("name", nargs="?", default="pilot")
    return top


def execute(options):
    if options.command == "setup":
        setup.everything()
    elif options.command == "selftest":
        selftest.main()
    elif options.command == "score":
        report.main(options.name)
    elif options.command == "violations":
        audit.main(options.name)
    else:
        key = os.environ.get("ANTHROPIC_API_KEY", "")
        if not key:
            raise BenchError("ANTHROPIC_API_KEY is not set. In this terminal, run: read -s ANTHROPIC_API_KEY && export ANTHROPIC_API_KEY")
        run.main(plan.from_options(options))


def main():
    try:
        execute(parser().parse_args())
    except BenchError as problem:
        print(f"bench: {problem}", file=sys.stderr)
        return 2
    except KeyboardInterrupt:
        print("\nbench: stopped. Run the same command again to go on.", file=sys.stderr)
        return 130
    return 0


sys.exit(main())
