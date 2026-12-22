"""gate-corpus: checks one native package against the conformance corpus.

Usage: gate-corpus <language> [suite ...]
       gate-corpus core
Exit 0 when every case, every rule file header and every minimum is satisfied.
"""

import sys
from pathlib import Path

from gate_corpus import contract, parse, run
from gate_corpus.effects import console, files
from gate_corpus.layout import Layout, path_segment
from gate_corpus.model import Case, Outcome

USAGE_ERROR = 2
CORE = "core"


def main(arguments: list[str]) -> int:
    if not arguments or (arguments[0] == CORE and len(arguments) != 1):
        console.usage()
        return USAGE_ERROR
    repository = files.repository()
    try:
        if arguments[0] == CORE:
            return _core(repository)
        return _language(Layout(repository, arguments[0]), set(arguments[1:]))
    except (OSError, ValueError, KeyError) as error:
        console.report([], [str(error)])
        return USAGE_ERROR


def _core(repository: Path) -> int:
    outcomes = contract.run(repository)
    if not outcomes:
        raise ValueError("the core contract suite has no fixtures")
    other = contract.table_problems(repository)
    console.report(outcomes, other)
    return int(_failed(outcomes) or bool(other))


def _language(layout: Layout, wanted: set[str]) -> int:
    if not files.exists(layout.command):
        raise ValueError(f"no analyzer for {layout.language} at {layout.command}")
    suites = _suites(layout, wanted)
    problems = [problem for suite, cases in suites.items() for problem in run.minimum_problems(suite, cases)]
    if problems:
        console.report([], problems)
        return USAGE_ERROR
    outcomes = run.run_cases(layout, [case for cases in suites.values() for case in cases])
    other = run.header_problems(layout)
    console.report(outcomes, other)
    return int(_failed(outcomes) or bool(other))


def _suites(layout: Layout, wanted: set[str]) -> dict[str, list[Case]]:
    rules = files.load_yaml(layout.rules)["rules"]
    native = {rule for rule, row in rules.items() if row["owner"] == "native"}
    applicable = {rule for rule in native if run.applies(rules[rule], layout.language)} | set(run.SPECIAL_SUITES)
    selected = wanted or applicable
    paths = {path.stem: path for path in files.suite_files(layout.cases)}
    _reject(f"unknown or inapplicable suites for {layout.language}", wanted - applicable)
    _reject("unknown suite files", set(paths) - native - set(run.SPECIAL_SUITES))
    _reject("missing suite files", selected - set(paths))
    return {suite: _load_suite(paths[suite]) for suite in sorted(selected)}


def _reject(message: str, names: set[str]) -> None:
    if names:
        raise ValueError(f"{message}: {', '.join(sorted(names))}")


def _load_suite(path: Path) -> list[Case]:
    document = files.load_yaml(path)
    if document.get("suite") != path.stem:
        raise ValueError(f"{path}: suite must match the file name")
    try:
        cases = parse.cases_of(document)
    except (KeyError, ValueError) as error:
        raise ValueError(f"{path}: invalid case metadata: {error}") from error
    seen: set[str] = set()
    for case in cases:
        name = path_segment(case.case_id)
        if name in seen:
            raise ValueError(f"{path}: duplicate case id {name!r}")
        seen.add(name)
    return cases


def _failed(outcomes: list[Outcome]) -> bool:
    return any(outcome.problems for outcome in outcomes)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
