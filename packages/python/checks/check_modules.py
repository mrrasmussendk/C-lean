"""Verify Python file dependencies through the native analyzer CLI."""

import json
import subprocess
import tempfile
import unittest
from pathlib import Path

PACKAGE = Path(__file__).resolve().parents[1]
DEFAULTS = PACKAGE.parents[1] / "corpus" / "defaults"


def graph_of(sources: dict[str, str]) -> dict:
    with tempfile.TemporaryDirectory() as directory:
        root = Path(directory)
        for path, text in sources.items():
            source = root / path
            source.parent.mkdir(parents=True, exist_ok=True)
            source.write_text(text, encoding="utf-8")
        command = [
            str(PACKAGE / "bin" / "gate-python"), "analyze", "--root", str(root), "--out", str(root / "out"),
            "--config", str(DEFAULTS / "gate.yaml"), "--architecture", str(DEFAULTS / "architecture.yaml"),
            "--today", "2026-01-01",
        ]
        result = subprocess.run(command, capture_output=True, text=True, timeout=30)
        if result.returncode:
            raise AssertionError(result.stderr)
        return json.loads((root / "out" / "graph.json").read_text(encoding="utf-8"))


def imports(graph: dict) -> list[tuple[str, str]]:
    return [(e["from"], e["to"]) for e in graph["edges"] if e["kind"] == "import"]


class ModuleTests(unittest.TestCase):
    def test_import_only_files_and_duplicate_aliases(self):
        graph = graph_of({
            "app.py": "import os, effects.startup\nimport effects.startup as boot\nimport app, generated.skip\n",
            "effects/startup.py": "from .config import SETTING as mode\n",
            "effects/config.py": "SETTING = True\n",
            "test_setup.py": "from effects import startup\n",
            "generated/skip.py": "import app\n",
        })
        nodes = {node["file"]: node for node in graph["nodes"]}
        self.assertEqual(set(nodes), {"app.py", "effects/startup.py", "effects/config.py", "test_setup.py"})
        self.assertTrue(all(node["kind"] == "module" for node in nodes.values()))
        self.assertTrue(nodes["test_setup.py"]["test"])
        self.assertEqual(nodes["effects/startup.py"]["component"], "effects")
        self.assertEqual(imports(graph), [
            ("python:app:app", "python:effects:effects.startup"),
            ("python:effects:effects.startup", "python:effects:effects.config"),
            ("python:test_setup:test_setup", "python:effects:effects.startup"),
        ])

    def test_package_exports_relative_and_nested_imports(self):
        graph = graph_of({
            "app.py": "from pkg import VALUE\nfrom pkg import child as module\n",
            "pkg/__init__.py": "from .internal import VALUE\n",
            "pkg/internal.py": "VALUE = True\n",
            "pkg/child.py": "from . import sibling\n",
            "pkg/sibling.py": "from .internal import *\n",
            "pkg/nested/job.py": "def run():\n    from .. import child\n",
            "test_package.py": "import pkg\n",
        })
        self.assertEqual(imports(graph), [
            ("python:app:app", "python:pkg:pkg"),
            ("python:app:app", "python:pkg:pkg.child"),
            ("python:pkg:pkg", "python:pkg:pkg.internal"),
            ("python:pkg:pkg.child", "python:pkg:pkg.sibling"),
            ("python:pkg:pkg.nested.job", "python:pkg:pkg.child"),
            ("python:pkg:pkg.sibling", "python:pkg:pkg.internal"),
            ("python:test_package:test_package", "python:pkg:pkg"),
        ])

    def test_src_layout_and_explicit_root_precedence(self):
        graph = graph_of({
            "app.py": "import setup\nfrom shop.price import rate\n",
            "src/shop/price.py": "rate = 1\n",
            "src/setup.py": "",
            "setup.py": "",
        })
        self.assertEqual(imports(graph), [
            ("python:app:app", "python:setup:setup"),
            ("python:app:app", "python:src:src.shop.price"),
        ])

    def test_root_package_and_distinct_class_and_module_ids(self):
        graph = graph_of({
            "__init__.py": "from . import util\n",
            "util.py": "import pkg.Color\n",
            "pkg/__init__.py": "class Color: pass\n",
            "pkg/Color.py": "",
        })
        nodes = {node["id"]: node for node in graph["nodes"]}
        self.assertEqual(nodes["python:pkg:pkg.Color"]["kind"], "type")
        self.assertEqual(nodes["python:pkg:pkg.Color#module"]["file"], "pkg/Color.py")
        self.assertEqual(imports(graph), [
            ("python:__init__:__init__", "python:util:util"),
            ("python:util:util", "python:pkg:pkg.Color#module"),
        ])


if __name__ == "__main__":
    unittest.main()
