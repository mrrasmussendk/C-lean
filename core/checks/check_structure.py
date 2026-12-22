"""Optional directory contracts, from configuration to the merge decision."""

import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
ADAPTER = REPOSITORY / "packages/python/bin/gate-python"
FIXTURE = REPOSITORY / "corpus/contract/pass-clean"


class StructureChecks(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="gate-structure-")
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name) / "project"
        shutil.copytree(FIXTURE, self.root)
        self.model = self.root / "architecture.yaml"
        self.original = self.model.read_text()

    def structure(self, rules):
        self.model.write_text(self.original + "\nstructure: " + rules + "\n")

    def write(self, name, text=""):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def gate(self, *args, expected=0):
        result = subprocess.run([GATE, *args], cwd=self.root, capture_output=True, text=True,
                                env={**os.environ, "TMPDIR": str(self.root.parent)}, timeout=30)
        self.assertEqual(expected, result.returncode, result.stdout + result.stderr)
        return result.stdout + result.stderr

    def stage(self, expected=0):
        return self.gate("check", "--stage", "structure", expected=expected)

    def test_optional_and_fast_without_snapshots_or_git_history(self):
        shutil.rmtree(self.root / ".gate")
        self.assertIn("no active structure rules", self.stage())
        self.structure("[]")
        self.stage()
        self.structure("[{path: src, required: [README.md]}]")
        self.assertIn("src/README.md", self.stage(1))
        self.write("src/README.md")
        self.write("src/extra.json")
        self.stage()

    def test_instructions_and_acknowledgement(self):
        self.structure("[{path: docs, required: [README.md], severity: warn}]")
        self.gate("instructions")
        instructions = (self.root / "AGENTS.md").read_text()
        self.assertIn("c-lean check --stage structure", instructions)
        self.assertIn("docs", instructions)
        self.assertIn("README.md", instructions)
        self.assertIn("warn STRUCTURE.missing docs/README.md", self.stage(1))
        self.write(".gate/acks.yaml", "fingerprints: ['STRUCTURE.missing|docs|docs/README.md']\n")
        self.assertIn("report STRUCTURE.missing docs/README.md", self.stage())

    def test_each_feature_has_its_own_layout_and_nested_restrictions(self):
        self.structure("""
  - path: src/features/*
    required: [domain/, index.ts]
    additional_files: false
  - path: src/features/*/domain/
    allowed: ["*.entity.ts", "value/**/*.ts"]""")
        self.write("src/features/a/domain/value/nested/id.ts")
        self.write("src/features/a/index.ts")
        self.write("src/features/b/domain/wrong.ts")
        self.write("src/features/b/readme.md")
        self.write("src/features/c/index.ts")
        self.write("src/features/c/domain")
        output = self.stage(1)
        self.assertIn("STRUCTURE.missing src/features/b/index.ts", output)
        self.assertIn("STRUCTURE.missing src/features/c/domain/", output)
        self.assertIn("STRUCTURE.unexpected src/features/b/domain/wrong.ts", output)
        self.assertIn("STRUCTURE.unexpected src/features/b/readme.md", output)
        self.assertNotIn("src/features/a/", output)

    def test_root_globs_allow_required_and_optional_files(self):
        self.structure("""
  - path: .
    required: ["src/**/*.py", "src/features/*/"]
  - path: src/
    required: ["**/*.py"]
    allowed: ["features/*/README.md"]""")
        self.write("src/main.py")
        self.assertIn("STRUCTURE.missing src/features/*/", self.stage(1))
        self.write("src/features/shop/README.md")
        self.stage()
        self.write("src/features/shop/surprise.txt")
        self.assertIn("STRUCTURE.unexpected src/features/shop/surprise.txt", self.stage(1))

    def test_directory_requirement_needs_a_file_in_a_subdirectory(self):
        self.structure("[{path: src, required: ['**/']}]")
        self.write("src/README.md")
        (self.root / "src/empty").mkdir()
        self.assertIn("STRUCTURE.missing src/**/", self.stage(1))
        self.write("src/empty/.keep")
        self.stage()

    def test_exclusions_and_symlinks(self):
        with (self.root / "gate.yaml").open("a") as config:
            config.write("\npaths: {excluded: [src/build]}\n")
        self.write(".c-leanignore", "# generated\nsrc/vendor/\n")
        self.write("src/build/file")
        self.write("src/vendor/file")
        self.write("src/ok.txt")
        (self.root / "src/link").symlink_to(self.root, target_is_directory=True)
        self.structure("[{path: src, allowed: [ok.txt, link]}]")
        self.stage()
        self.structure("[{path: src, required: [build/, vendor/, link/]}]")
        self.assertIn("3 block", self.stage(1))

    def test_merge_gate_severity_and_stage_isolation(self):
        self.gate("check", "--offline")
        self.structure("[{path: ., required: [NOTICE]}]")
        self.gate("check", "--offline", "--stage", "boundaries")
        self.assertIn("block STRUCTURE.missing NOTICE", self.gate("check", "--offline", expected=1))
        self.write(".gate/baseline.yaml", "fingerprints: ['STRUCTURE.missing|.|NOTICE']\n")
        self.assertIn("report STRUCTURE.missing NOTICE", self.gate("check", "--offline"))
        self.structure("""
  - {path: ., required: [LICENSE], severity: report}
  - {path: ., required: [COPYING], severity: off}""")
        output = self.gate("check", "--offline")
        self.assertIn("report STRUCTURE.missing LICENSE", output)
        self.assertNotIn("COPYING", output)
        self.write("LICENSE")
        self.assertNotIn("STRUCTURE.", self.gate("check", "--offline"))

    def test_malformed_contract_fails_policy_validation(self):
        for rules in ("{}", "[42]", "[{path: src}]", "[{required: [file]}]",
                      "[{path: src, allowed: '*.py'}]", "[{path: src, required: [null]}]",
                      "[{path: .//, required: [README.md]}]",
                      "[{path: src, required: [../file]}]", "[{path: /src, allowed: []}]",
                      "[{path: src, allowed: [], additional_files: true}]",
                      "[{path: ., allowed: [], additional_files: no}]",
                      "[{path: ., allowed: [], allowd: []}]", "[{path: ., allowed: [], severity: typo}]"):
            with self.subTest(rules=rules):
                self.structure(rules)
                output = self.gate("policy", "check", expected=2)
                self.assertIn("architecture.yaml:", output)
                self.assertIn("structure", output)

    def test_online_gate_checks_committed_files_even_when_locally_fixed(self):
        def git(*args):
            subprocess.run(["git", "-c", "user.name=Tester", "-c", "user.email=t@example.org", *args],
                           cwd=self.root, check=True, timeout=10)

        shutil.rmtree(self.root / ".gate")
        self.structure("[{path: src, required: [README.md], allowed: []}]")
        self.write("gate.yaml", "spec: 1.0\nlanguages: [python]\nimplementers: [bot]\nprotected: [gate.yaml]\n"
                   f"packages:\n  python:\n    command: {ADAPTER}\n"
                   "tests:\n  commands:\n    python: sh suite.sh\n")
        self.write("suite.sh", "echo '<testsuite/>' > \"$GATE_JUNIT\"\n")
        git("init", "--quiet")
        git("add", "gate.yaml", "architecture.yaml", "suite.sh")
        git("commit", "-qm", "setup")
        self.write("src/extra.txt")
        git("add", "changes", "src")
        git("commit", "-qm", "change")
        (self.root / "src/extra.txt").unlink()
        self.write("src/README.md")
        self.stage()
        output = self.gate("check", "--base", "HEAD^", expected=1)
        self.assertIn("block STRUCTURE.unexpected src/extra.txt", output)
        self.assertIn("block STRUCTURE.missing src/README.md", output)


if __name__ == "__main__":
    unittest.main()
