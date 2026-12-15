"""Module-level imports participate in architecture checks without a function call."""

import json
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
FIXTURES = REPOSITORY / "corpus/contract"
APP = {"id": "python:app:app.orders", "kind": "module", "component": "app", "file": "app/orders.py", "line": 1}
STORE = {"id": "python:store:store.db", "kind": "module", "component": "store", "file": "store/db.py", "line": 1}


class ModuleChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="module-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        shutil.copytree(FIXTURES / "pass-clean", self.root, dirs_exist_ok=True)

    def graph(self, revision, source=APP, target=STORE, *, imported=True):
        edge = {"kind": "import", "from": source["id"], "to": target["id"]}
        document = {"spec": "1.0", "language": "python", "nodes": [source, target], "edges": [edge] if imported else []}
        (self.root / f".gate/{revision}/python/graph.json").write_text(json.dumps(document))

    def check(self, stage, expected):
        result = subprocess.run([GATE, "check", "--offline", "--stage", stage, "--root", self.root],
                                capture_output=True, text=True, timeout=20)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout

    def test_import_only_addition_and_removal_need_declaration(self):
        for added, verb in ((True, "adds"), (False, "removes")):
            with self.subTest(verb=verb):
                self.graph("base", imported=not added)
                self.graph("out", imported=added)
                report = self.check("delta", 1)
                self.assertIn("C2.undeclared", report)
                self.assertIn(f"{verb} component edge app -> store", report)
                self.assertIn("--import-->", report)

    def test_declared_import_satisfies_delta(self):
        shutil.copytree(FIXTURES / "c2-declared-edge", self.root, dirs_exist_ok=True)
        payment = {"id": "python:pay:pay.gateway", "kind": "module", "component": "pay",
                   "file": "pay/gateway.py", "line": 1}
        self.graph("base", target=payment, imported=False)
        self.graph("out", target=payment)
        self.check("delta", 0)
        self.graph("out", target=payment, imported=False)
        self.assertIn("C2.unobserved", self.check("delta", 1))

    def test_call_replaced_with_import_keeps_same_component_edge(self):
        # The base fixture has an app -> store call and no imports.
        self.graph("out")
        self.check("delta", 0)

    def test_unmapped_production_module_blocks_even_without_edges(self):
        self.graph("base", imported=False)
        self.graph("out", target=STORE | {"component": ""}, imported=False)
        report = self.check("delta", 1)
        self.assertIn("C2.unmapped", report)
        self.assertIn("module python:store:store.db", report)

    def test_test_imports_are_excluded_from_production_delta(self):
        self.graph("base", imported=False)
        for source, target in ((APP | {"test": True}, STORE), (APP, STORE | {"test": True})):
            self.graph("out", source, target)
            self.check("delta", 0)

    def test_imports_across_boundaries_respect_exports_including_tests(self):
        (self.root / "architecture.yaml").write_text(
            'components:\n- {name: app, paths: ["app/**"]}\n'
            '- {name: store, paths: ["store/**"], exports: ["store/api/**"]}\n'
            'edges: [{from: app, to: store}]\n')
        for test in (False, True):
            with self.subTest(test=test):
                source = APP | {"test": test}
                self.graph("out", source)
                report = self.check("boundaries", 1)
                self.assertIn("BOUNDARY.internal", report)
                self.assertIn("--import-->", report)
                self.assertIn("store/db.py", report)
                self.graph("out", source, STORE | {"id": "python:store:store.api.db", "file": "store/api/db.py"})
                self.check("boundaries", 0)


if __name__ == "__main__":
    unittest.main()
