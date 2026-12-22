"""A successful analyzer must still produce valid documents for every case."""

import json
import tempfile
import unittest
from pathlib import Path

from gate_corpus import parse, run
from gate_corpus.model import Case, Policy

RULE_CASE = Case("AR01", "c1-passed-on", "conforming", ("AR01",))
RUN = {"tool": {"driver": {"name": "gate-python"}}, "results": []}
SARIF = {"version": "2.1.0", "runs": [RUN]}
NATIVE = {"spec": "1.0", "language": "python"}
NODE = {"kind": "function", "component": "app", "file": "a.py", "line": 1}
NODES = [NODE | {"id": "a"}, NODE | {"id": "b"}]
EDGE = {"from": "a", "to": "b", "kind": "call"}
GRAPH = NATIVE | {"nodes": NODES, "edges": [EDGE]}
UNITS = NATIVE | {"units": []}
VALID = {"findings.sarif": SARIF, "graph.json": GRAPH, "units.json": UNITS, "expected.yaml": {"findings": []}}


def problems(documents: dict, case: Case = RULE_CASE) -> str:
    with tempfile.TemporaryDirectory() as directory:
        root = Path(directory)
        for name, value in documents.items():
            contents = value if isinstance(value, str) else json.dumps(value)
            (root / name).write_text(contents, encoding="utf-8")
        return " ".join(run._problems(case, root, root, Policy("python", {"AR01": "block"})))


class OutputTests(unittest.TestCase):
    def test_all_outputs_required_even_when_expecting_no_findings(self):
        self.assertEqual(problems(VALID), "")
        for name in ("findings.sarif", "graph.json", "units.json"):
            with self.subTest(name=name):
                self.assertIn(name, problems({key: value for key, value in VALID.items() if key != name}))
                self.assertIn(name, problems(VALID | {name: "{"}))
                self.assertIn(name, problems(VALID | {name: {}}))

    def test_sarif_requires_one_complete_run(self):
        for runs in ([], [RUN, RUN], [{}], [RUN | {"results": [{}]}], [RUN | {"results": None}]):
            with self.subTest(runs=runs):
                self.assertIn("findings.sarif", problems(VALID | {"findings.sarif": SARIF | {"runs": runs}}))

    def test_validate_suppressed_results_before_filtering(self):
        location = {"artifactLocation": {"uri": "a.py"}, "region": {"startLine": 1}}
        result = {
            "ruleId": "AR01", "level": "error", "message": {"text": "AR01: flag parameter"},
            "partialFingerprints": {"gate/v1": "AR01|a.py|a"}, "locations": [{"physicalLocation": location}],
            "suppressions": [{"kind": "inSource"}],
        }
        valid = SARIF | {"runs": [RUN | {"results": [result]}]}
        self.assertEqual(problems(VALID | {"findings.sarif": valid}), "")
        for changes in ({"locations": []}, {"suppressions": "no"}, {"level": "block"}):
            invalid = SARIF | {"runs": [RUN | {"results": [result | changes]}]}
            self.assertIn("findings.sarif", problems(VALID | {"findings.sarif": invalid}))

    def test_severity_must_match_the_policy(self):
        location = {"artifactLocation": {"uri": "a.py"}, "region": {"startLine": 1}}
        result = {"ruleId": "AR01", "message": {"text": "AR01: flag"}, "partialFingerprints": {"gate/v1": "x"},
                  "locations": [{"physicalLocation": location}]}
        case = Case("AR01", "v1-if", "violating", ("AR01",))
        expected = {"findings": [{"rule": "AR01", "file": "a.py", "line": 1}]}
        for level, problem in (("error", ""), ("warning", "warn AR01"), ("note", "report AR01")):
            sarif = SARIF | {"runs": [RUN | {"results": [result | {"level": level}]}]}
            found = problems(VALID | {"findings.sarif": sarif, "expected.yaml": expected}, case)
            self.assertEqual("", found) if level == "error" else self.assertIn(problem, found)

    def test_severity_comes_from_gate_yaml_before_the_spec(self):
        rules = {"SZ01": {"severity": "block"}, "SZ02": {"severity": "block"}, "SZ05": {"severity": "warn"}}
        config = {"rules": {"SZ01": {"severity": "report"}, "SZ02": {"severity": False}, "SZ05": {"limit": 9}}}
        self.assertEqual({"SZ01": "report", "SZ02": "off", "SZ05": "warn"}, parse.severities_of(rules, config))
        self.assertEqual("block", parse.severities_of(rules, {"rules": None})["SZ01"])

    def test_graph_integrity_before_set_comparison(self):
        reverse = {"from": "b", "to": "a", "kind": "call"}
        invalid = [
            ({"nodes": NODES + NODES}, "duplicate node"),
            ({"edges": [EDGE, EDGE]}, "duplicate edge"),
            ({"nodes": NODES[::-1]}, "sorted by id"),
            ({"edges": [reverse, EDGE]}, "sorted by (from, to, kind)"),
            ({"edges": [EDGE | {"to": "missing"}]}, "distinct graph nodes"),
            ({"edges": [EDGE | {"to": "a"}]}, "distinct graph nodes"),
        ]
        for changes, reason in invalid:
            with self.subTest(changes=changes):
                self.assertIn(reason, problems(VALID | {"graph.json": GRAPH | changes}))

    def test_native_schema_enforced(self):
        wrong_line = GRAPH | {"nodes": [NODES[0] | {"line": True}]}
        self.assertIn("nodes[0].line", problems(VALID | {"graph.json": wrong_line}))
        self.assertIn("units[0]", problems(VALID | {"units.json": UNITS | {"units": [{}]}}))
        self.assertIn("language", problems(VALID | {"units.json": UNITS | {"language": "csharp"}}))

    def test_malformed_expectations_fail_the_case(self):
        self.assertIn("expected.yaml", problems(VALID | {"expected.yaml": {}}))
        self.assertIn("expected.yaml", problems(VALID | {"expected.yaml": "findings: ["}))
        self.assertIn("violating", problems(VALID, Case("AR01", "v1-if", "violating", ("AR01",))))
        quoted_boolean = VALID | {"expected.yaml": {"equal": "false"}}
        self.assertIn("equal: false", problems(quoted_boolean, Case("HASH", "ne1-operator", "different", ())))
