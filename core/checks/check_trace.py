"""C3 must resolve span IDs within each language report and OTLP trace."""

import json
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
FIXTURE = REPOSITORY / "corpus/contract/c3-trace-edge"


def span(identifier, parent, component, **fields):
    return {"spanId": identifier, "parentSpanId": parent, **fields,
            "attributes": [{"key": "gate.component", "value": {"stringValue": component}}]}


class TraceChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="trace-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        shutil.copytree(FIXTURE, self.root, dirs_exist_ok=True)
        self.out = self.root / ".gate/out"
        shutil.copytree(self.out / "python", self.out / "typescript")
        self.config = (self.root / "gate.yaml").read_text()

    def report(self, language, spans):
        traces = {"resourceSpans": [{"scopeSpans": [{"spans": spans}]}]}
        (self.out / language / "traces.json").write_text(json.dumps(traces))

    def check(self, languages, expected):
        listing = "\n".join(f"- {language}" for language in languages)
        (self.root / "gate.yaml").write_text(self.config.replace("- python", listing))
        result = subprocess.run([GATE, "check", "--offline", "--stage", "trace", "--root", self.root],
                                capture_output=True, text=True, timeout=20)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout

    def test_native_reports_reuse_span_ids_in_either_language_order(self):
        self.report("python", [span("p0", "", "app"), span("c0", "p0", "store")])
        self.report("typescript", [span("p0", "", "store"), span("c0", "p0", "app")])
        for order in [("python", "typescript"), ("typescript", "python")]:
            with self.subTest(order=order):
                result = self.check(order, 1)
                self.assertIn("store -> app", result)
                self.assertNotIn("C3.unexercised", result)

    def test_repeated_ids_in_distinct_traces_within_one_report(self):
        self.report("python", [
            span("p0", "", "app", traceId="first"), span("c0", "p0", "store", traceId="first"),
            span("p0", "", "store", traceId="second"), span("c0", "p0", "app", traceId="second"),
        ])
        self.assertIn("store -> app", self.check(["python"], 1))

    def test_missing_parent_does_not_bind_to_another_language(self):
        self.report("python", [span("p0", "", "store")])
        self.report("typescript", [span("c0", "p0", "app")])
        self.check(["python", "typescript"], 0)


if __name__ == "__main__":
    unittest.main()
