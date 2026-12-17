"""Verify GitHub-backed approvals with real Git history and a local gh API double."""

import json
import os
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml

REPOSITORY = Path(__file__).resolve().parents[2]
GATE = REPOSITORY / "core/bin/gate"
ADAPTER = REPOSITORY / "packages/python/bin/gate-python"
PULL = "repos/org/repo/pulls/42"
REVIEWS = PULL + "/reviews?per_page=100"
GH = """#!/usr/bin/env python3
import json
import os
import sys
from pathlib import Path

root = Path(__file__).parent
args = sys.argv[1:]
api = json.loads((root / "responses.json").read_text())
endpoint = next((arg for arg in args if arg in api), None)
with (root / "requests").open("a") as log:
    print(endpoint, file=log)
if "api" not in args or "--hostname github.com" not in " ".join(args).replace("=", " "):
    sys.exit("expected GitHub API on github.com")
if endpoint is None or api[endpoint] is None:
    sys.exit("API unavailable")
if (root / "require-token").exists() and os.environ.get("GH_TOKEN") != "review-test-token":
    sys.exit("missing GitHub review credentials")
if "/reviews?" in endpoint and not {"--slurp", "--paginate"}.issubset(args):
    sys.exit("expected paginated reviews")
print(json.dumps(api[endpoint]))
"""


class VerifiedApprovals(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory(prefix="gate-reviews-")
        self.addCleanup(scratch.cleanup)
        self.temp = Path(scratch.name)
        self.root = self.temp / "project"
        self.root.mkdir()
        self.config = self.root / "gate.yaml"
        self.record = self.root / "changes/demo.yaml"
        self.requests = self.temp / "requests"
        self.requests.touch()
        gh = self.temp / "gh"
        gh.write_text(GH)
        gh.chmod(0o755)
        self.api = {"user": {"login": "alice", "type": "User"}}
        self.env = {key: value for key, value in os.environ.items()
                    if not key.startswith(("GITHUB_", "GH_", "GIT_", "CLEAN_"))}
        self.env.update(PATH=str(self.temp) + os.pathsep + os.environ["PATH"],
                        TMPDIR=str(self.temp), CLEAN_PR_NUMBER="42", GIT_CONFIG_GLOBAL=os.devnull)
        self.git("init", "--quiet")
        self.git("config", "user.name", "Local Reviewer")
        self.git("config", "user.email", "local@example.org")

    def git(self, *args):
        return subprocess.check_output(["git", *args], cwd=self.root, env=self.env, text=True, timeout=10).strip()

    def commit(self, message):
        self.git("add", ".")
        self.git("commit", "-qm", message)
        return self.git("rev-parse", "HEAD")

    def invoke(self, *args, passed=True):
        (self.temp / "responses.json").write_text(json.dumps(self.api))
        result = subprocess.run([GATE, *args], cwd=self.root, env=self.env,
                                text=True, capture_output=True, timeout=30)
        self.assertIn(result.returncode, (0,) if passed else (1, 2), result.stdout + result.stderr)

    def propose(self, required=1, acceptance="acceptance: [Return the invoice total]"):
        config = {"spec": "1.0", "languages": ["python"], "implementers": ["agent-bot"],
                  "protected": ["gate.yaml", "changes/**"], "packages": {"python": {"command": str(ADAPTER)}}}
        if required:
            config["approvals"] = {"repository": "org/repo", "reviewers": ["alice", "bob"], "required": required}
        self.config.write_text(yaml.safe_dump(config))
        (self.root / "architecture.yaml").write_text('components: [{name: app, paths: ["*.py"]}]\n')
        (self.root / ".gitignore").write_text(".gate/\n")
        self.base = self.commit("baseline")
        self.git("branch", "baseline")
        self.record.parent.mkdir()
        self.record.write_text(f"id: demo\nreason: feature\nactor: customer\n{acceptance}\n")
        self.commit("propose")

    def approved_change(self, **options):
        self.propose(**options)
        self.invoke("change", "approve", "demo")
        self.approved = self.commit("approve")
        (self.root / "invoice.py").write_text("def total(amount: int) -> int:\n    return amount\n")
        self.head = self.commit("implement")
        self.api[PULL] = {"head": {"sha": self.head}, "base": {"sha": self.base, "repo": {"full_name": "org/repo"}},
                          "user": {"login": "author"}, "state": "open"}
        self.api[REVIEWS] = [[self.review()]]

    def review(self, login="alice", *, number=1, state="APPROVED", sha=None, kind="User"):
        return {"id": number, "user": {"login": login, "type": kind},
                "state": state, "commit_id": sha or self.head}

    def check(self, passed=False):
        self.invoke("check", "--stage", "rules", "--base", "baseline", passed=passed)

    def test_generated_workflow_rechecks_the_reviewed_commit(self):
        self.propose()
        self.invoke("init")
        workflow = yaml.load((self.root / ".github/workflows/gate.yml").read_text(), Loader=yaml.BaseLoader)
        self.assertIn("pull_request", workflow["on"])
        self.assertEqual({"submitted", "edited", "dismissed"}, set(workflow["on"]["pull_request_review"]["types"]))
        self.assertEqual({"contents": "read", "pull-requests": "read"}, workflow["permissions"])
        steps = workflow["jobs"]["gate"]["steps"]
        self.assertEqual("${{ github.event.pull_request.head.sha }}", steps[0]["with"]["ref"])
        self.assertEqual("false", steps[0]["with"]["persist-credentials"])
        self.assertEqual("0", steps[0]["with"]["fetch-depth"])
        self.assertEqual("${{ github.token }}", steps[-1]["env"]["CLEAN_GITHUB_TOKEN"])
        self.assertEqual("${{ github.event.pull_request.number }}", steps[-1]["env"]["CLEAN_PR_NUMBER"])
        self.assertEqual("${{ github.event.pull_request.base.sha }}", steps[-1]["env"]["CLEAN_BASE"])
        self.assertIn('--base "$CLEAN_BASE"', steps[-1]["run"])

    def test_exact_head_and_authenticated_login(self):
        self.approved_change()
        self.assertEqual("alice", yaml.safe_load(self.record.read_text())["approval"]["approver"])
        self.check(passed=True)
        self.assertTrue({"user", PULL, REVIEWS}.issubset(self.requests.read_text().splitlines()))

    def test_local_identity_cannot_replace_authenticated_reviewer(self):
        self.propose()
        self.git("config", "user.name", "alice")
        original = self.record.read_text()
        for account in (None, {"login": "mallory", "type": "User"}, {"login": "alice", "type": "Bot"}):
            with self.subTest(account=account):
                self.api["user"] = account
                self.invoke("change", "approve", "demo", passed=False)
                self.assertEqual(original, self.record.read_text())

    def test_invalid_policy_never_falls_back_to_local_approval(self):
        self.propose()
        config = yaml.safe_load(self.config.read_text())
        valid = config["approvals"]
        for change in ({"required": 0}, {"required": 3}, {"reviewers": ["alice", "Alice"]},
                       {"reviewers": ["alice", "agent-bot"]}, {"repository": "org"},
                       {"requierd": 1}):
            with self.subTest(change=change):
                config["approvals"] = valid | change
                self.config.write_text(yaml.safe_dump(config))
                self.invoke("change", "approve", "demo", passed=False)
                self.assertNotIn("approval", yaml.safe_load(self.record.read_text()))

    def test_wrong_pull_request_or_unavailable_api(self):
        self.approved_change()
        valid = self.api[PULL]
        for change in ({"head": {"sha": self.approved}}, {"base": valid["base"] | {"sha": self.head}},
                       {"base": {"sha": self.base, "repo": {"full_name": "org/other"}}},
                       {"state": "closed"}, {"user": {"login": "alice"}}):
            with self.subTest(change=change):
                self.api[PULL] = valid | change
                self.check()
        self.api[PULL] = None
        self.check()
        self.api[PULL] = valid
        self.api[REVIEWS] = None
        self.check()

    def test_stale_untrusted_or_revoked_reviews(self):
        self.approved_change()
        for reviews in ([], [self.review(sha=self.approved)], [self.review("mallory")], [self.review("bob")],
                        [self.review(kind="Bot")], [self.review(state="DISMISSED")],
                        [self.review(), self.review(number=2, state="CHANGES_REQUESTED")]):
            with self.subTest(reviews=reviews):
                self.api[REVIEWS] = [reviews]
                self.check()

    def test_bad_review_pagination_does_not_crash_or_authorize(self):
        self.approved_change()
        self.api[REVIEWS] = [self.review()]
        self.check()

    def test_comment_after_reapproval_does_not_revoke_it(self):
        self.approved_change()
        self.api[REVIEWS] = [[self.review(state="CHANGES_REQUESTED")],
                             [self.review("Alice", number=2), self.review(number=3, state="COMMENTED")]]
        self.check(passed=True)

    def test_threshold_counts_distinct_reviewers_across_pages(self):
        self.approved_change(required=2)
        self.check()
        self.api[REVIEWS].append([self.review(number=2)])
        self.check()
        self.api[REVIEWS].append([self.review("bob", number=3)])
        self.check(passed=True)

    def test_head_cannot_remove_the_base_requirement(self):
        self.approved_change()
        config = yaml.safe_load(self.config.read_text())
        del config["approvals"]
        self.config.write_text(yaml.safe_dump(config))
        self.api[PULL]["head"]["sha"] = self.commit("remove verified review policy")
        self.api[REVIEWS] = [[]]
        self.check()

    def test_target_review_policy_still_checks_digest_when_head_opts_out(self):
        self.approved_change()
        config = yaml.safe_load(self.config.read_text())
        del config["approvals"]
        config["require_human_approval"] = False
        self.config.write_text(yaml.safe_dump(config))
        self.record.write_text(self.record.read_text().replace("actor: customer", "actor: someone-else"))
        self.head = self.commit("Change a signed field and remove the policy")
        self.api[PULL]["head"]["sha"] = self.head
        self.api[REVIEWS] = [[self.review()]]
        self.check()

    def test_stricter_target_tip_takes_precedence_over_the_merge_base(self):
        self.approved_change()
        self.git("switch", "--quiet", "baseline")
        config = yaml.safe_load(self.config.read_text())
        config["approvals"]["required"] = 2
        self.config.write_text(yaml.safe_dump(config))
        self.api[PULL]["base"]["sha"] = self.commit("raise the reviewer threshold")
        self.git("switch", "--quiet", "-")
        self.check()

    def test_uncommitted_source_is_outside_the_review(self):
        self.approved_change()
        (self.root / "invoice.py").write_text("def total(amount: int) -> int:\n    return amount + 1\n")
        self.check()

    def test_missing_pr_number_fails_closed(self):
        self.approved_change()
        self.env.pop("CLEAN_PR_NUMBER")
        self.check()

    def test_rejected_review_prevents_acceptance_command_execution(self):
        self.env["CLEAN_GITHUB_TOKEN"] = "review-test-token"
        (self.temp / "require-token").touch()
        verifier = self.temp / "verify-demo"
        verifier.write_text('#!/bin/sh\ntest -z "$CLEAN_GITHUB_TOKEN$GH_TOKEN" || exit 1\ntouch "$TMPDIR/verified-demo"\n')
        verifier.chmod(0o755)
        self.approved_change(acceptance="""acceptance:
  - id: total
    description: Return the invoice total
    verification: {type: test, command: verify-demo}""")
        marker = self.temp / "verified-demo"
        self.api[REVIEWS] = [[self.review("mallory")]]
        self.check()
        self.assertFalse(marker.exists())
        self.api[REVIEWS] = [[self.review()]]
        self.check(passed=True)
        self.assertTrue(marker.exists())

    def test_acceptance_cannot_change_reviewed_sources_and_pass(self):
        verifier = self.temp / "verify-demo"
        verifier.write_text('#!/bin/sh\necho "# changed while checking" >> invoice.py\n')
        verifier.chmod(0o755)
        self.approved_change(acceptance="""acceptance:
  - id: total
    description: Return the invoice total
    verification: {type: test, command: verify-demo}""")
        self.check()
        self.assertIn("changed while checking", (self.root / "invoice.py").read_text())

    def test_offline_cannot_reuse_successful_online_evidence(self):
        self.approved_change()
        self.check(passed=True)
        saved = {"commits": [{"id": self.approved, "author": "Local Reviewer", "paths": ["changes/demo.yaml"]},
                             {"id": self.head, "author": "Local Reviewer", "paths": ["invoice.py"]}]}
        (self.root / ".gate/changeset.yaml").write_text(yaml.safe_dump(saved))
        self.invoke("check", "--offline", "--stage", "rules", passed=False)

    def test_no_policy_keeps_local_approval_and_never_uses_gh(self):
        self.env.pop("CLEAN_PR_NUMBER")
        self.approved_change(required=0)
        self.assertEqual("Local Reviewer", yaml.safe_load(self.record.read_text())["approval"]["approver"])
        self.check(passed=True)
        self.assertFalse(self.requests.read_text())


if __name__ == "__main__":
    unittest.main()
