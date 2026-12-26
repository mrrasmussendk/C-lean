"""JavaScript adapter checks using the real CLI, Node test runner and Git worktrees."""
import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

REPO = Path(__file__).resolve().parents[3]
GATE = REPO / "core/bin/gate"
ADAPTER = REPO / "packages/javascript/bin/gate-javascript"


class JavaScript(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory(prefix="gate-javascript-")
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name) / "project"
        self.root.mkdir()
        self.out = self.root / ".gate/out/javascript"
        self.invoke("git", "init", "-q")

    def invoke(self, *args, expected=0, **env):
        result = subprocess.run(args, cwd=self.root, text=True, capture_output=True, timeout=90,
                                env={**os.environ, "GATE_AUTO_UPDATE": "0", "TMPDIR": str(self.root.parent), **env})
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def write(self, name, text):
        file = self.root / name
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text)

    def read(self, name):
        return json.loads((self.out / name).read_text())

    def adapter(self, verb, *args):
        return self.invoke(ADAPTER, verb, "--root", self.root, "--config", self.root / "gate.yaml",
                           "--out", self.out, "--architecture", self.root / "architecture.yaml", *args)

    def commit(self):
        self.invoke("git", "add", ".")
        self.invoke("git", "-c", "user.name=Tester", "-c", "user.email=t@example.org", "commit", "-qm", "test")

    def test_init_and_node_test_runner(self):
        self.write("lib/calc.js", 'function add(a,b) { return a - b; } module.exports = {add};')
        self.write("src/use.mjs", 'import {add} from "../lib/calc.js"; export function sum(x,y) { return add(x,y); }')
        test = ('import test from "node:test"; import assert from "node:assert/strict"; '
                'import {sum} from "../src/use.mjs"; test("sum", () => assert.equal(sum(4,2), 2));')
        self.write("test/example.mjs", test)
        self.invoke(GATE, "init")
        config = (self.root / "gate.yaml").read_text()
        self.assertEqual(["javascript"], yaml.safe_load(config)["languages"])
        self.assertIn("javascript", (self.root / ".github/workflows/gate.yml").read_text())
        self.assertFalse((self.root / "tsconfig.json").exists())
        self.assertEqual({"lib/calc.js", "src/use.mjs", "test/example.mjs"},
                         {n["file"] for n in self.read("graph.json")["nodes"]})
        public = {n["id"] for n in self.read("graph.json")["nodes"] if n["public"]}
        self.assertIn("javascript:-:lib/calc.js.add(?,?)", public)
        command = 'node --test --test-reporter=junit test/example.mjs > "$GATE_JUNIT"'
        self.write("gate.yaml", config.replace("commands: {}", "commands:\n    javascript: " + command))
        self.commit()
        self.write("lib/calc.js", 'function add(a,b) { return a + b; } module.exports = {add};')
        self.write("test/example.mjs", test.replace("2), 2", "2), 6"))
        self.commit()
        self.invoke(GATE, "check", "--stage", "tests", "--base", "HEAD^")
        self.assertTrue(self.read("mutants.json")["switched"])
        mutants = self.read("mutation.json")["files"]["lib/calc.js"]["mutants"]
        self.assertEqual([("ArithmeticOperator", "Killed"), ("ReturnValue", "Killed")], sorted((m["mutatorName"], m["status"]) for m in mutants))
        trace = (self.out / "trace-edges.jsonl").read_text().splitlines()
        self.assertIn({"from": "src", "to": "lib"}, list(map(json.loads, trace)))
        self.assertEqual("", self.invoke("git", "status", "--porcelain"))

    def test_mixed_project_uses_separate_roots_and_jsconfig(self):
        self.write("jsconfig.json", '{"compilerOptions":{"moduleResolution":"bundler","module":"esnext",'
                                    '"paths":{"@lib/*":["./lib/*"]}}}')
        self.write("tsconfig.json", '{"compilerOptions":{"strict":true}}')
        self.write("package.json", '{"name":"shop"}')
        self.write("lib/calc.cjs", 'exports.add = (a,b) => a + b;')
        self.write("lib/calc.mjs", 'export function sub(a,b) { return a - b; }')
        self.write("app.js", 'const {add} = require("./lib/calc.cjs"); function run() { return add(1,1); }')
        self.write("view.jsx", 'import {sub} from "@lib/calc.mjs"; export const View = () => <div>{sub(1,1)}</div>;')
        self.write("app.spec.js", 'import("./lib/calc.mjs");')
        self.write("typed.ts", 'export const x: number = 1;')
        self.write("generated.js", "// @generated\nexport const data = true;")
        self.write("dist/bundle.js", "function bundled() {}")
        self.write(".c-leanignore", "ignored\n")
        self.write("ignored/legacy.js", "function old() {}")
        self.invoke(GATE, "init")
        config = yaml.safe_load((self.root / "gate.yaml").read_text())
        self.assertEqual({"javascript", "typescript"}, set(config["languages"]))
        graph = self.read("graph.json")
        self.assertEqual("javascript", graph["language"])
        self.assertIn("javascript:shop:lib/calc.cjs.add(?,?)", {n["id"] for n in graph["nodes"] if n["public"]})
        modules = {n["file"]: n for n in graph["nodes"] if n["kind"] == "module"}
        self.assertEqual({"lib/calc.cjs", "lib/calc.mjs", "app.js", "view.jsx", "app.spec.js"}, set(modules))
        self.assertTrue(modules["app.spec.js"]["test"])
        self.assertEqual({"typed.ts"}, {n["file"] for n in self.read("../typescript/graph.json")["nodes"]})
        imports = {(e["from"], e["to"]) for e in graph["edges"] if e["kind"] == "import"}
        for source, target in [("app.js", "lib/calc.cjs"), ("view.jsx", "lib/calc.mjs"),
                               ("app.spec.js", "lib/calc.mjs")]:
            self.assertIn(("javascript:shop:" + source, "javascript:shop:" + target), imports)
        self.write("app.js", "export function tooMany(a,b,c,d,e) { return a; }")
        self.assertIn("SZ04", self.invoke(GATE, "check", "--file", "app.js", expected=1))
        self.adapter("analyze", "--today", "2026-01-01")
        run = self.read("findings.sarif")["runs"][0]
        self.assertEqual("gate-javascript", run["tool"]["driver"]["name"])
        self.assertNotIn("ER02", {r["ruleId"] for r in run["results"]})

    def test_jsdoc_null_checks_and_commonjs_assertions(self):
        self.write("gate.yaml", 'paths: {tests: ["**/*.test.cjs"]}\n')
        self.write("architecture.yaml", "components: []\n")
        self.write("api.js", """/** @returns {number} */
exports.bad = function() { return null; };
/** @param {number} x */
function value(x) { return x; }
value(null);
function untyped() { return null; }
""")
        self.write("api.test.cjs", """const {strictEqual: equal} = require("node:assert");
test("valid", () => equal(1,1));
test("missing", () => {});
""")
        self.adapter("analyze", "--today", "2026-01-01")
        findings = self.read("findings.sarif")["runs"][0]["results"]
        def lines(rule):
            return sorted(r["locations"][0]["physicalLocation"]["region"]["startLine"]
                          for r in findings if r["ruleId"] == rule)
        self.assertEqual([2, 5], lines("ER02"))
        self.assertEqual([3], lines("TS01"))

    def test_node_module_formats_and_directives(self):
        self.write("gate.yaml", 'paths: {tests: ["**/*.test.cjs"]}\n')
        self.write("architecture.yaml", 'components: [{name: app, paths: ["**"]}]\n')
        self.write("package.json", '{"type":"module"}')
        self.write("jsconfig.json", '{"compilerOptions":{"moduleDetection":"force"}}')
        self.write("__gate_mutant.cjs", "// @generated by a different tool")
        self.write("esm.js", 'console.log(4 + 2);')
        self.write("legacy/package.json", '{"type":"commonjs"}')
        self.write("legacy/run.js", '#!/usr/bin/env node\n"use strict";\nconsole.log(4 + 2);')
        self.write("legacy/run.mjs", 'console.log(4 + 2);')
        self.write("run.cjs", 'console.log(4 + 2);')
        self.write("view.jsx", 'export const View = () => <span>{4 + 2}</span>;')
        self.write("unit.test.cjs", 'console.log(4 + 2);')
        self.adapter("mutants", "--switch")
        ids = {m["file"]: m["id"] for m in self.read("mutants.json")["mutants"]}
        self.assertEqual({"esm.js", "legacy/run.js", "legacy/run.mjs", "run.cjs", "view.jsx"}, set(ids))
        self.assertEqual("// @generated by a different tool", (self.root / "__gate_mutant.cjs").read_text())
        self.assertTrue((self.root / "legacy/run.js").read_text().startswith('#!/usr/bin/env node\n"use strict";'))
        for source, mutant in ids.items():
            if source.endswith(".jsx"):
                continue
            self.assertEqual("6", self.invoke("node", source).strip())
            self.assertEqual("2", self.invoke("node", source, GATE_MUTANT=mutant).strip())


if __name__ == "__main__":
    unittest.main()
