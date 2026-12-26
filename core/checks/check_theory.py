"""Black-box checks for declared policies, API variance and shared behavior examples."""
import copy
import json
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
FIXTURE = REPOSITORY / "corpus/contract/fitness-holds"


def domain(**changes):
    return {"type": "number", "nullable": False, **changes}


def operation():
    return {"id": "double", "parameters": [{"name": "x", "required": True, "domain": domain(min=0, max=100)}],
            "result": domain(min=0, max=200), "examples": [{"arguments": [2], "result": 4}]}


class TheoryChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="theory-check-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name) / "repository"
        shutil.copytree(FIXTURE, self.root)

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")

    def document(self, name, data):
        self.write(name, json.dumps(data))

    def invoke(self, *args, expected=0):
        result = subprocess.run([str(GATE), *args, "--root", str(self.root)], capture_output=True, text=True, timeout=20)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def stage(self, stage, expected=0):
        return self.invoke("check", "--offline", "--stage", stage, expected=expected)

    def api(self, before, after):
        self.document(".gate/base/api.json", {"operations": before})
        self.document(".gate/api.json", {"operations": after})

    def graph(self, nodes, edges):
        self.document(".gate/out/python/graph.json", {"nodes": nodes, "edges": edges})

    def test_compatible_extension_and_input_output_variance(self):
        before = operation()
        after = copy.deepcopy(before)
        after["parameters"][0]["domain"] = domain()
        after["parameters"].append({"name": "hint", "required": False, "domain": domain()})
        after["result"] = domain(min=1, max=199)
        self.api([before], [after, {**operation(), "id": "extra"}])
        self.stage("compatibility")
        self.api([after], [before])
        self.assertIn("postcondition", self.stage("compatibility", 1))

    def test_breaking_contract_changes(self):
        changes = [lambda op: op["parameters"][0]["domain"].update(min=1),
                   lambda op: op["result"].update(max=201),
                   lambda op: op["result"].update(nullable=True),
                   lambda op: op["parameters"][0].update(name="renamed"),
                   lambda op: op["parameters"].append({"name": "new", "required": True, "domain": domain()})]
        for change in changes:
            with self.subTest(change=change):
                before, after = operation(), operation()
                change(after)
                self.api([before], [after])
                self.assertIn("API.compatibility", self.stage("compatibility", 1))
        self.api([operation()], [])
        self.assertIn("removed", self.stage("compatibility", 1))
        (self.root / ".gate/api.json").unlink()
        self.assertIn("removed", self.stage("compatibility", 1))

    def test_enum_variance_and_optional_parameters(self):
        before = operation()
        before["parameters"][0].update(required=False, domain={"type": "string", "nullable": True, "values": ["a"]})
        after = copy.deepcopy(before)
        after["parameters"][0]["domain"]["values"].append("b")
        self.api([before], [after])
        self.stage("compatibility")
        after["parameters"][0]["required"] = True
        self.api([before], [after])
        self.stage("compatibility", 1)

    def test_offline_api_requires_explicit_baseline(self):
        self.document(".gate/api.json", {"operations": [operation()]})
        self.assertIn("saved base contract", self.stage("compatibility", 2))
        self.api([], [operation()])
        self.stage("compatibility")

    def test_malformed_contract_cannot_become_unconstrained(self):
        for invalid in ({"min": "0"}, {"max": float("inf")}, {"nullable": "false"}, {"minumum": 10}, {"type": "object"}, {"values": []}):
            with self.subTest(invalid=invalid):
                op = operation()
                op["result"].update(invalid)
                self.api([], [op])
                self.stage("compatibility", 2)
        self.api([], [operation(), operation()])
        self.assertIn("duplicate", self.stage("compatibility", 2))
        self.write(".gate/api.json", '{"operations":[],"operations":[]}')
        self.stage("compatibility", 2)

    def test_metric_intersections_report_conflicting_sources_without_running_commands(self):
        self.write(".gate/fitness/LOW.yaml", "id: LOW\ndefinition: lower\nseverity: block\ncommand: missing\nmetric: size\nmin: 20\n")
        self.write(".gate/fitness/HIGH.yaml", "id: HIGH\ndefinition: upper\nseverity: block\ncommand: missing\nmetric: size\nmax: 10\n")
        result = self.stage("policy", 1)
        self.assertIn("LOW.min", result)
        self.assertIn("HIGH.max", result)
        self.assertFalse((self.root / "fitness-ran").exists())
        self.write(".gate/fitness/HIGH.yaml", "id: HIGH\ndefinition: upper\nseverity: report\ncommand: missing\nmetric: size\nmax: 10\n")
        self.stage("policy")

    def test_policy_command_needs_no_snapshots_or_commands(self):
        shutil.rmtree(self.root / ".gate/out")
        self.invoke("policy", "check")
        self.write(".gate/fitness/LOW.yaml", "id: LOW\ndefinition: lower\nseverity: block\ncommand: missing\nmin: 20\nratchet: down\n")
        self.assertIn("unknown", self.invoke("policy", "check"))

    def test_pure_effect_declarations_conflict(self):
        self.write("architecture.yaml", 'components: [{name: app, paths: ["app/**"], effect: true, pure: true}]\nedges: []\n')
        self.assertIn("POLICY.component", self.stage("policy", 1))

    def test_transitive_effect_unknown_and_resolved_purity(self):
        self.write("architecture.yaml", 'components: [{name: app, paths: ["app/**"], pure: true}]\nedges: []\n')
        nodes = [{"id": name, "kind": "function", "component": "app", "file": "app/a.py", "line": 1, "effectsComplete": True} for name in ("a", "b", "c")]
        edges = [{"from": a, "to": b, "kind": "call"} for a, b in (("a", "b"), ("b", "c"), ("c", "b"))]
        self.graph(nodes, edges)
        self.stage("effects")
        nodes[-1]["effect"] = True
        self.graph(nodes, edges)
        self.assertIn("a -> b -> c", self.stage("effects", 1))
        nodes[-1].pop("effect")
        nodes[-1].pop("effectsComplete")
        self.graph(nodes, edges)
        result = self.stage("effects", 1)
        self.assertIn("EFFECT.unknown", result)
        self.assertNotIn("EFFECT.transitive", result)
        nodes[-1]["effectsComplete"] = True
        edges.append({"from": "c", "to": "external", "kind": "call"})
        self.graph(nodes, edges)
        self.stage("effects", 1)

    def test_information_hiding_for_calls_and_type_dependencies(self):
        self.write("architecture.yaml", 'components:\n- {name: client, paths: ["client/**"]}\n- {name: adapter, paths: ["adapter/**"], exports: ["adapter/api/**"]}\nedges: []\n')
        nodes = [{"id": "a", "kind": "function", "component": "client", "file": "client/a.py"},
                 {"id": "b", "kind": "type", "component": "adapter", "file": "adapter/internal/store.py"}]
        for kind in ("call", "construct", "type_reference", "inherit"):
            self.graph(nodes, [{"from": "a", "to": "b", "kind": kind}])
            self.assertIn("BOUNDARY.internal", self.stage("boundaries", 1))
        nodes[1]["file"] = "adapter/api/store.py"
        self.graph(nodes, [{"from": "a", "to": "b", "kind": "type_reference"}])
        self.stage("boundaries")

    def test_invalid_policy_shapes_fail_clearly(self):
        for value in ('[false]', 'maybe'):
            self.write("architecture.yaml", f'components: [{{name: app, paths: ["app/**"], pure: {value}}}]\nedges: []\n')
            self.stage("policy", 2)
        self.write("architecture.yaml", 'components: [{name: app, paths: ["app/**"], exports: "*"}]\nedges: []\n')
        self.stage("boundaries", 2)
        self.write("architecture.yaml", 'components: [{name: app, paths: ["app/**"]}, {name: app, paths: ["other/**"]}]\nedges: []\n')
        self.stage("boundaries", 2)

    def test_shared_contracts_run_every_implementation_and_fail_on_mismatch(self):
        self.api([], [operation()])
        self.write(".gate/contracts.yaml", "implementations:\n  first: tools/first\n  second: tools/second\n")
        for name in ("first", "second"):
            self.write(f"tools/{name}", f"#!/bin/sh\ncat > {name}-input\necho 4\n")
            (self.root / f"tools/{name}").chmod(0o755)
        self.invoke("contracts", "test")
        for name in ("first", "second"):
            self.assertEqual({"operation": "double", "arguments": [2]}, json.loads((self.root / f"{name}-input").read_text()))
        self.write("tools/second", "#!/bin/sh\necho 5\n")
        self.assertIn("second failed", self.invoke("contracts", "test", expected=1))
        self.stage("contracts", 1)
        self.write("tools/second", "#!/bin/sh\necho 4\nexit 1\n")
        self.invoke("contracts", "test", expected=1)

    def test_closed_contract_input_cannot_pass_with_an_expected_output(self):
        # A request larger than the pipe buffer guarantees the write cannot finish.
        op = operation()
        op["parameters"][0]["domain"] = domain(type="string")
        op["examples"][0]["arguments"] = ["x" * (2 ** 20)]
        self.api([], [op])
        self.write(".gate/contracts.yaml", "implementations: {early: tools/early}\n")
        self.write("tools/early", "#!/bin/sh\nexec 0<&-\necho 4\n")
        (self.root / "tools/early").chmod(0o755)
        result = self.invoke("contracts", "test", expected=1)
        self.assertIn("cannot send input", result)

    def test_contract_early_exit_with_more_input_than_a_pipe_can_buffer(self):
        op = operation()
        op["parameters"][0]["domain"] = domain(type="string")
        op["examples"][0]["arguments"] = ["x" * (2 * 1024 * 1024)]
        self.api([], [op])
        self.write(".gate/contracts.yaml", "implementations: {early: tools/early}\n")
        self.write("tools/early", "#!/bin/sh\necho 5\nexit 7\n")
        (self.root / "tools/early").chmod(0o755)
        output = self.invoke("contracts", "test", expected=1)
        self.assertIn("early failed", output)
        self.assertIn("exit 7", output)

    def test_shared_contract_validation_and_stage_isolation(self):
        self.api([], [operation()])
        self.write(".gate/contracts.yaml", "implementations: {test: missing-program}\n")
        self.stage("compatibility")
        self.invoke("contracts", "test", expected=1)
        for bad in ("implementations: {}", "implementations: {test: ''}", "implementations: {test: missing}\ntimeout_seconds: 0"):
            self.write(".gate/contracts.yaml", bad)
            self.invoke("contracts", "test", expected=2)
        self.write(".gate/contracts.yaml", "implementations: {test: missing}\n")
        op = operation()
        op["examples"][0]["arguments"] = [-1]
        self.api([], [op])
        self.assertIn("violate", self.invoke("contracts", "test", expected=2))
        op["examples"] = []
        self.api([], [op])
        self.invoke("contracts", "test", expected=2)

    def test_generated_instructions_reflect_advisory_and_architecture_policies(self):
        self.write("architecture.yaml", 'components: [{name: app, paths: ["app/**"], pure: true, exports: []}]\nedges: []\n')
        self.invoke("instructions")
        instructions = (self.root / "AGENTS.md").read_text()
        self.assertIn("severity report", instructions)
        self.assertIn("unknown evidence blocks", instructions)
        self.assertIn("exported paths: none", instructions)
        self.assertNotIn("A new test must fail for a fault no existing test catches", instructions)

    def test_c4_redundancy_is_left_to_the_nightly_run_unless_strict(self):
        shutil.rmtree(self.root)
        shutil.copytree(REPOSITORY / "corpus/contract/c4-redundant-test", self.root)
        config = (self.root / "gate.yaml").read_text()
        self.assertIn("does not establish redundancy", self.stage("tests", 1))
        self.write("gate.yaml", config.replace("  redundancy: block\n", ""))
        self.assertNotIn("C4.redundant", self.stage("tests"))
        self.write("gate.yaml", config.replace("redundancy: block", "redundancy: off"))
        self.assertNotIn("C4.redundant", self.stage("tests"))
        self.write("gate.yaml", config.replace("redundancy: block", "redundancy: typo"))
        self.stage("tests", 2)


if __name__ == "__main__":
    unittest.main()
