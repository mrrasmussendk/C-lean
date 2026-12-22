"""Pure conversion of loaded YAML and JSON documents into the harness model."""

from typing import Any

from gate_corpus.model import Case, Edge, Finding, Graph, Node, Policy

Document = dict[str, Any]

SEVERITIES = {"error": "block", "warning": "warn", "note": "report"}


def cases_of(document: Document) -> list[Case]:
    suite = _text(document, "suite")
    return [_case(suite, row) for row in _rows(document, "cases")]


def _case(suite: str, row: Document) -> Case:
    name = _text(row, "id")
    rules = row.get("rules", [suite])
    if not isinstance(rules, list) or not all(isinstance(rule, str) and rule.strip() for rule in rules):
        raise ValueError(f"{name}: rules must be a list of rule IDs")
    if suite not in rules:
        raise ValueError(f"{name}: rules must include {suite}")
    return Case(suite, name, _text(row, "kind"), tuple(rules))


def _rows(document: Document, field: str) -> list[Document]:
    rows = document[field]
    if not isinstance(rows, list) or not all(isinstance(row, dict) for row in rows):
        raise ValueError(f"{field} must be an array of objects")
    return rows


def _text(document: Document, field: str) -> str:
    value = document[field]
    if not isinstance(value, str) or not value.strip():
        raise ValueError(f"{field} must be a nonempty string")
    return value


def _line(value: object) -> int:
    if type(value) is not int or value < 1:
        raise ValueError("finding line must be a positive integer")
    return value


def severities_of(rules: Document, config: Document) -> dict[str, str]:
    """The severity of each rule in the spec, unless gate.yaml sets another. YAML reads a bare `off` as false."""
    own = {rule: row["severity"] or "off" for rule, row in (config.get("rules") or {}).items() if "severity" in row}
    return {rule: _text(row, "severity") for rule, row in rules.items()} | own


def expected_findings(document: Document, case: Case, policy: Policy) -> frozenset[Finding]:
    rows = _rows(document, "findings")
    findings = frozenset(_expected(row, policy) for row in rows)
    rules = {finding.rule for finding in findings}
    if case.kind == "violating" and case.suite not in rules:
        raise ValueError(f"violating case must expect a {case.suite} finding")
    if case.kind == "conforming" and case.suite in rules:
        raise ValueError(f"conforming case must not expect a {case.suite} finding")
    return findings


def _expected(row: Document, policy: Policy) -> Finding:
    rule = _text(row, "rule")
    return Finding(rule, _text(row, "file"), _line(row["line"]), policy.severities[rule])


def expected_equal(document: Document, case: Case) -> bool:
    equal = case.kind == "equal"
    if document["equal"] is not equal:
        raise ValueError(f"{case.kind} case must specify equal: {str(equal).lower()}")
    return equal


def sarif_findings(document: Document, language: str) -> frozenset[Finding]:
    runs = _rows(document, "runs")
    if document["version"] != "2.1.0" or len(runs) != 1:
        raise ValueError("expected SARIF 2.1.0 with exactly one run")
    if runs[0]["tool"]["driver"]["name"] != f"gate-{language}":
        raise ValueError(f"expected tool.driver.name gate-{language}")
    findings: set[Finding] = set()
    for result in _rows(runs[0], "results"):
        finding = _sarif_finding(result)
        if not result.get("suppressions"):
            findings.add(finding)
    return frozenset(findings)


def _sarif_finding(result: Document) -> Finding:
    if result["level"] not in SEVERITIES:
        raise ValueError("expected level error, warning or note")
    if result.get("suppressions", []) not in ([], [{"kind": "inSource"}]):
        raise ValueError("expected an inSource suppression or none")
    _text(result["message"], "text")
    _text(result["partialFingerprints"], "gate/v1")
    locations = _rows(result, "locations")
    if not locations:
        raise ValueError("finding has no location")
    location = locations[0]["physicalLocation"]
    uri = _text(location["artifactLocation"], "uri")
    line = _line(location["region"]["startLine"])
    return Finding(_text(result, "ruleId"), uri, line, SEVERITIES[result["level"]])


def graph_of(document: Document) -> Graph:
    nodes = [_node(row) for row in _rows(document, "nodes")]
    edges = [_edge(row) for row in _rows(document, "edges")]
    symbols = {node.symbol for node in nodes}
    if len(nodes) != len(symbols):
        raise ValueError("duplicate node ID")
    if len(edges) != len(set(edges)):
        raise ValueError("duplicate edge (from, to, kind)")
    for edge in edges:
        if edge.source == edge.target or not {edge.source, edge.target} <= symbols:
            raise ValueError(f"edge must connect two distinct graph nodes: {edge.source} -> {edge.target}")
    return Graph(frozenset(nodes), frozenset(edges))


def native_graph(document: Document) -> Graph:
    graph = graph_of(document)
    nodes = [node["id"] for node in document["nodes"]]
    edges = [(edge["from"], edge["to"], edge["kind"]) for edge in document["edges"]]
    if nodes != sorted(nodes):
        raise ValueError("nodes must be sorted by id")
    if edges != sorted(edges):
        raise ValueError("edges must be sorted by (from, to, kind)")
    return graph


def _node(row: Document) -> Node:
    if not isinstance(row["component"], str):
        raise ValueError("component must be a string")
    return Node(_text(row, "id"), _text(row, "kind"), row["component"])


def _edge(row: Document) -> Edge:
    return Edge(_text(row, "from"), _text(row, "to"), _text(row, "kind"))


def hashes_named(document: Document, name: str) -> list[str]:
    return [unit["hash"] for unit in document["units"] if _function_name(unit["id"]) == name]


def _function_name(symbol: str) -> str:
    qualified = symbol.split("(")[0]
    return qualified.replace(":", ".").split(".")[-1]
