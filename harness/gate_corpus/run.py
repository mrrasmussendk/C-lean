"""Runs corpus cases for one language and collects what does not match."""

from concurrent.futures import ThreadPoolExecutor
from functools import partial
from pathlib import Path

from gate_corpus import compare, parse, schema
from gate_corpus.effects import files, process
from gate_corpus.layout import Layout
from gate_corpus.model import Case, Outcome, Policy

SPECIAL_SUITES = {"GRAPH": {"graph"}, "HASH": {"equal", "different"}}


def run_cases(layout: Layout, cases: list[Case]) -> list[Outcome]:
    jobs = process.corpus_jobs()
    if jobs == 1:
        return [run_case(layout, case) for case in cases]
    # The C# launcher publishes to a shared directory on first use.
    if layout.language == "csharp":
        build = process.run([str(layout.command), "--version"])
        if build.code:
            raise ValueError(f"{layout.command} --version exited with code {build.code}: {build.error.strip()}")
    # Each process has its own output directory. map keeps failures in discovery order.
    with ThreadPoolExecutor(max_workers=jobs) as pool:
        return list(pool.map(partial(run_case, layout), cases))


def run_case(layout: Layout, case: Case) -> Outcome:
    fixture = layout.fixture(case)
    if not files.exists(fixture / "expected.yaml"):
        return Outcome(case, ("every fixture must include an expected.yaml file",), str(fixture))
    analysis = _analysis(layout, fixture)
    rules = files.load_yaml(layout.rules)["rules"]
    policy = Policy(layout.language, parse.severities_of(rules, files.load_yaml(analysis.config)))
    with files.output_directory() as directory:
        out = Path(directory)
        failure = process.analyze(analysis, fixture, out)
        if failure:
            return Outcome(case, (failure,), str(fixture))
        return Outcome(case, tuple(_problems(case, fixture, out, policy)), str(fixture))


def _analysis(layout: Layout, fixture: Path) -> process.Analysis:
    config = _own_or_default(fixture, layout.defaults, "gate.yaml")
    architecture = _own_or_default(fixture, layout.defaults, "architecture.yaml")
    return process.Analysis(layout.command, config, architecture)


def _own_or_default(fixture: Path, defaults: Path, name: str) -> Path:
    own = fixture / name
    return own if files.exists(own) else defaults / name


def _problems(case: Case, fixture: Path, out: Path, policy: Policy) -> list[str]:
    # Every successful analysis owes all three documents, even for a single-rule case.
    try:
        name = "findings.sarif"
        actual = parse.sarif_findings(files.load_json(out / name), policy.language)
        name = "graph.json"
        graph = parse.native_graph(schema.native_document(out / name, policy.language))
        name = "units.json"
        units = schema.native_document(out / name, policy.language)
        name = "expected.yaml"
        expected = files.load_yaml(fixture / name)
        if case.kind == "graph":
            return compare.graph_problems(parse.graph_of(expected), graph)
        if case.kind in SPECIAL_SUITES["HASH"]:
            left, right = parse.hashes_named(units, "left"), parse.hashes_named(units, "right")
            return compare.hash_problems(parse.expected_equal(expected, case), left, right)
        return compare.finding_problems(case, parse.expected_findings(expected, case, policy), actual)
    except KeyError as error:
        return [f"{name}: missing required field {error}"]
    except (OSError, ValueError, TypeError, RecursionError) as error:
        return [f"{name}: {error}"]


def header_problems(layout: Layout) -> list[str]:
    rules = files.load_yaml(layout.rules)["rules"]
    native = [rule for rule, row in rules.items() if applies(row, layout.language)]
    return [problem for rule in native for problem in _header(layout, rule, str(rules[rule]["definition"]))]


def applies(row: dict[str, object], language: str) -> bool:
    languages = row.get("languages", [language])
    return row["owner"] == "native" and isinstance(languages, list) and language in languages


def _header(layout: Layout, rule: str, definition: str) -> list[str]:
    # The JavaScript and TypeScript launchers share one rule implementation.
    package = layout.package.parent / "typescript" if layout.language == "javascript" else layout.package
    found = files.rule_files(package, rule)
    if len(found) != 1:
        return [f"{rule}: expected one rule file named {rule}.*, found {len(found)}"]
    return compare.header_problems(rule, definition, files.first_lines(found[0]))


def minimum_problems(suite: str, cases: list[Case]) -> list[str]:
    if not cases:
        return [f"{suite}: suite has no cases"]
    allowed = SPECIAL_SUITES.get(suite, set(compare.REQUIRED_KINDS))
    invalid = [f"{suite}/{case.case_id}: invalid kind {case.kind!r}" for case in cases if case.kind not in allowed]
    return invalid if suite in SPECIAL_SUITES else invalid + compare.minimum_problems(suite, cases)
