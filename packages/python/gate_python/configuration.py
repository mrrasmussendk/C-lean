"""Turns gate.yaml, architecture.yaml and the glossary into the Config the rules read. Pure."""

import re
from dataclasses import dataclass

from yaml import MappingNode

from gate_python import textlines, yamltree
from gate_python.model import Component, Config, InputError, Inputs, Problem, SourceFile
from gate_python.rule_table import BY_ID, LEVELS, OFF, ROWS
from gate_python.yamltree import Entry

STANDARD = "standard"
THOROUGH = "thorough"
DATE = re.compile(r"\d{4}-\d{2}-\d{2}")


def config_of(inputs: Inputs) -> Config:
    if not DATE.fullmatch(inputs.today):
        raise InputError(_date_problem(inputs.today))
    gate = yamltree.document(inputs.config)
    paths = yamltree.child(gate, "paths") or gate
    rules = [_known(entry) for entry in yamltree.members(yamltree.child(gate, "rules"))]
    architecture = yamltree.document(inputs.architecture)
    return Config(
        tests=_test_paths(gate, paths),
        generated=yamltree.texts(yamltree.child(paths, "generated")) + _excluded(paths, inputs),
        limits={row.rule: row.limit for row in ROWS} | dict(pair for entry in rules for pair in _limit(entry)),
        severities={row.rule: row.severity for row in ROWS}
        | dict(pair for entry in rules for pair in _severity(entry)),
        components=tuple(_component(entry) for entry in yamltree.members(yamltree.child(architecture, "components"))),
        banned=dict(pair for glossary in inputs.glossaries for pair in _banned(glossary)),
        today=inputs.today,
        mutants=_mutants(yamltree.child(gate, "tests")),
    )


@dataclass(frozen=True)
class LineRange:
    path: str
    start: int
    end: int


def line_ranges(filters: tuple[SourceFile, ...]) -> tuple[LineRange, ...] | None:
    """The line ranges of a --lines file, or None when no file was given and every line is wanted."""
    if not filters:
        return None
    rows = [
        row for source in filters for row in yamltree.members(yamltree.required(yamltree.document(source), "lines"))
    ]
    return tuple(_line_range(row) for row in rows)


def _line_range(row: Entry) -> LineRange:
    path = yamltree.text(yamltree.required(row, "path"))
    return LineRange(
        path, yamltree.number(yamltree.required(row, "start")), yamltree.number(yamltree.required(row, "end"))
    )


def _date_problem(today: str) -> Problem:
    return Problem("", 0, 0, f"--today is '{today}' but must be a date. Pass it as YYYY-MM-DD")


def _known(entry: Entry) -> Entry:
    rule = yamltree.last_key(entry)
    if rule not in BY_ID:
        raise yamltree.failure(
            entry, f"names the rule '{rule}', which spec/rules.yaml does not define. Use a rule ID from the spec"
        )
    return entry


def _test_paths(gate: Entry, paths: Entry) -> tuple[str, ...]:
    """Legacy flat configs list test globs. A top-level mapping holds test commands and budgets."""
    tests = yamltree.child(paths, "tests")
    if paths is gate and tests is not None and isinstance(tests.node, MappingNode):
        return ()
    return yamltree.texts(tests)


def _mutants(tests: Entry | None) -> str:
    """Which mutants the tests have to notice. The key `tests` may also hold a legacy list of paths."""
    named = yamltree.child(tests, "mutants") if tests is not None and isinstance(tests.node, MappingNode) else None
    if named is None:
        return STANDARD
    if yamltree.text(named) not in (STANDARD, THOROUGH):
        raise yamltree.failure(named, f"is '{yamltree.text(named)}' but must be {STANDARD} or {THOROUGH}. Use one of the two")
    return yamltree.text(named)


def _excluded(paths: Entry, inputs: Inputs) -> tuple[str, ...]:
    """The folders and files a human left out of the gate, treated as generated code: read, never judged.

    Each entry stands for itself and for everything under it, so legacy, legacy/ and legacy/** mean the same.
    """
    listed = yamltree.texts(yamltree.child(paths, "excluded")) + tuple(_ignore_lines(inputs))
    folders = [entry.strip("/") for entry in listed]
    return tuple(pattern for folder in folders for pattern in (folder, f"{folder}/**"))


def _ignore_lines(inputs: Inputs) -> list[str]:
    """The entries of the ignore file: one per line, without blank lines and lines that start with #."""
    lines = [line.strip() for ignore in inputs.ignores for line in textlines.lines_of(ignore.text)]
    return [line for line in lines if line and not line.startswith("#")]


def _limit(entry: Entry) -> list[tuple[str, int]]:
    limit = yamltree.child(entry, "limit")
    return [(yamltree.last_key(entry), yamltree.number(limit))] if limit else []


def _severity(entry: Entry) -> list[tuple[str, str]]:
    severity = yamltree.child(entry, "severity")
    if severity is None:
        return []
    if yamltree.text(severity) not in (*LEVELS, OFF):
        raise yamltree.failure(
            severity, f"is '{yamltree.text(severity)}' but must be block, warn, report or off. Use one of the four"
        )
    return [(yamltree.last_key(entry), yamltree.text(severity))]


def _component(entry: Entry) -> Component:
    name = yamltree.text(yamltree.required(entry, "name"))
    paths = yamltree.texts(yamltree.required(entry, "paths"))
    return Component(name, paths, yamltree.flag(yamltree.child(entry, "effect")))


def _banned(glossary: SourceFile) -> list[tuple[str, str]]:
    terms = yamltree.members(yamltree.child(yamltree.document(glossary), "terms"))
    return [pair for entry in terms for pair in _synonyms(entry)]


def _synonyms(entry: Entry) -> list[tuple[str, str]]:
    term = yamltree.text(yamltree.required(entry, "term"))
    return [(word.lower(), term) for word in yamltree.texts(yamltree.child(entry, "banned"))]
