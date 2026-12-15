"""Regression tests for corpus inventory, selection and temporary outputs."""

import unittest
from pathlib import Path
from unittest.mock import patch

from gate_corpus import __main__ as cli
from gate_corpus import run
from gate_corpus.effects import console, files, process
from gate_corpus.layout import Layout
from gate_corpus.model import Case


class DiscoveryTests(unittest.TestCase):
    def test_unknown_selection_fails_even_alongside_real_suite(self) -> None:
        with patch.object(console, "report"), patch.object(run, "run_case") as analyze:
            for arguments in (["python", "SZ10"], ["python", "SZ01", "SZ10"], ["csharp", "GR01"]):
                self.assertNotEqual(cli.main(arguments), 0)
            analyze.assert_not_called()

    def test_full_selection_requires_each_applicable_suite(self) -> None:
        layout = Layout(files.repository(), "python")
        for missing in ("GR01", "HASH", "GRAPH"):
            paths = [path for path in files.suite_files(layout.cases) if path.stem != missing]
            with patch.object(files, "suite_files", return_value=paths):
                with self.assertRaisesRegex(ValueError, missing):
                    cli._suites(layout, set())

    def test_empty_contract_directory_fails(self) -> None:
        with patch.object(files, "directories", return_value=[]), patch.object(console, "report"):
            self.assertNotEqual(cli.main(["core"]), 0)

    def test_python_only_rule(self) -> None:
        for language in ("python", "typescript", "csharp"):
            suites = cli._suites(Layout(files.repository(), language), set())
            self.assertEqual("GR01" in suites, language == "python")

    def test_duplicate_case_ids_and_duplicate_suite_declarations(self) -> None:
        row = {"id": "sample", "kind": "edge"}
        document = {"suite": "SZ01", "cases": [row, row]}
        with patch.object(files, "load_yaml", return_value=document):
            with self.assertRaisesRegex(ValueError, "duplicate case id"):
                cli._load_suite(Path("SZ01.yaml"))
            with self.assertRaisesRegex(ValueError, "suite must match"):
                cli._load_suite(Path("SZ02.yaml"))

    def test_empty_and_mixed_suites_cannot_skip_minimums(self) -> None:
        for suite in ("SZ01", "HASH", "GRAPH"):
            self.assertTrue(run.minimum_problems(suite, []))
        bad = Case("SZ01", "sample", "graph", ("SZ01",))
        self.assertTrue(run.minimum_problems("SZ01", [bad]))

    def test_case_metadata_cannot_silence_the_rule_being_tested(self) -> None:
        row = {"id": "sample", "kind": "conforming"}
        invalid = [{"id": None}, {"kind": None}, {"rules": None}, {"rules": "SZ01"}, {"rules": ["SZ02"]}]
        for changes in invalid:
            document = {"suite": "SZ01", "cases": [row | changes]}
            with patch.object(files, "load_yaml", return_value=document):
                with self.assertRaisesRegex(ValueError, "invalid case metadata"):
                    cli._load_suite(Path("SZ01.yaml"))

    def test_fixture_components_are_single_names(self) -> None:
        layout = Layout(files.repository(), "python")
        for invalid in ("", ".", "..", "/absolute", "a/b", r"a\b", "C:drive"):
            with self.assertRaises(ValueError):
                Layout(layout.repository, invalid)
            with self.assertRaises(ValueError):
                layout.fixture(Case("SZ01", invalid, "edge", ()))
            with self.assertRaises(ValueError):
                layout.fixture(Case(invalid, "sample", "edge", ()))

    def test_each_invocation_cleans_up_only_its_own_output(self) -> None:
        layout = Layout(files.repository(), "python")
        case = cli._suites(layout, {"GR01"})["GR01"][0]
        with patch.object(process, "analyze", return_value="failed") as analyze:
            run.run_case(layout, case)
            run.run_case(layout, case)
        first, second = [call.args[-1] for call in analyze.call_args_list]
        self.assertNotEqual(first, second)
        self.assertFalse(files.exists(first) or files.exists(second))
        self.assertTrue(files.exists(layout.fixture(case) / "expected.yaml"))
