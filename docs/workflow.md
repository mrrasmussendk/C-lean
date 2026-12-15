# Working on a change

[Back to the overview](../README.md) · [CLI reference](cli.md)

## Using the gate in a repository

```sh
c-lean init                             # gate.yaml, a drafted architecture.yaml, CI job, hooks
c-lean change new add-invoices          # changes/add-invoices.yaml, to fill in: a proposal, by anyone
c-lean change list                      # the records, those that wait for a human first
c-lean change approve add-invoices      # by someone who is not an implementer identity
c-lean check --base origin/main         # exit 0 pass, 1 blocked, 2 gate failed, 3 conflict filed
c-lean fitness                          # measure the repository's own fitness functions now
c-lean tests nightly                    # full kill matrix; then: c-lean tests prune
c-lean conflict "SZ01 and the task cannot both be satisfied"
```

`c-lean check` runs each native package on the merge base and on the head, then the
stages listed by `c-lean check --help`, including policy consistency, API compatibility,
shared contracts, effects and exported boundaries. `--stage <name>` runs one.
`--offline` skips git and the native packages and uses saved native evidence in
`.gate/`. Selected repository extensions still execute; fitness ratchets have no base
checkout. Online stage selection may still collect shared analysis and test evidence.
Use the full check in CI; a single stage is a diagnostic scope.

Files a human owns, all protected from the implementer identity:

| File | Content |
| --- | --- |
| `gate.yaml` | Languages, implementer identities, thresholds, protected paths |
| `architecture.yaml` | Components, path globs, allowed edges, effect components, boundaries |
| `changes/<id>.yaml` | One change record per change (C1), with its approval digest. The implementer may propose one; only a human approves it |
| `.gate/baseline.yaml` | Fingerprints of accepted existing violations: reported, not enforced |
| `.gate/acks.yaml` | Fingerprints of acknowledged warn-level findings |
| `.gate/mutation-ignore.yaml`, `.gate/mutation-waivers.yaml` | C4 ignore list and human waivers |
| `gate.lock` | Pass verdicts of the judge (C5) |

## Proposed by the agent, approved by a human

A change starts from a change record, and the agent may write it. What it cannot do is
approve it.

1. **The agent proposes.** It runs `c-lean change new <id>`, fills in the reason, who asked,
   the acceptance criteria, the edges and the tests the change will touch, and commits that
   file alone. Then it stops and asks. The instructions `c-lean init` writes to `CLAUDE.md`
   and `AGENTS.md` tell it to.
2. **A human reads and approves.** `c-lean change list` shows what waits, `c-lean change show
   <id>` prints one record, and `c-lean change approve <id>` prints what the record commits
   the change to, records a digest of its fields, and names the edges that still have
   to go into `architecture.yaml`. The human commits the file.
3. **The agent implements.** `c-lean check` passes C1 only from here on.

```
$ c-lean change list
Change records in changes/: 3, of which 1 wait for a human
  add-invoices              proposed, waits for approval
  fix-rounding              approved by marc on 2026-11-30
  split-orders              approved by marc on 2026-12-01
```

The default policy uses local Git metadata. It helps detect accidental edits and
implementer commits. A Git author name can be changed, so the digest alone cannot
authenticate a reviewer.

- `c-lean change approve` refuses when git's `user.name` is listed under `implementers`.
- An approval block is text anyone could type, so it counts only when the last commit that
  changed the record is not an implementer's. A record the agent committed with an
  approval in it, forged or copied, is blocked (`C1.approval`).
- The digest covers the fields C-Lean checks, including the verification command. A record edited after approval is blocked (`C1.edited`)
  until it is approved again; the agent may withdraw the approval and propose anew.
- The record is the one protected path open to the implementer, and only the record of its
  own change: touching or deleting another one is still HD02.
- The record and its approval come before the first implementation commit (`C2.order`), so
  nothing is built on a proposal nobody has read.

## Executable acceptance criteria

A change can combine automated checks and human judgment. For example, put the
following in `changes/add-invoices.yaml` before approval.

```yaml
acceptance:
  - id: total
    description: Adding 20 kr. of tax to 80 kr. gives a total of 100 kr.
    verification: {type: test, command: tools/verify-invoice}
  - id: layout
    description: Customers can locate the tax amount on the printed invoice.
    verification: {type: human}
```

The project supplies the executable `tools/verify-invoice`. It must exit zero when
the example passes. Use a single executable with space-separated arguments.
The gate starts it in the repository root, without a shell. Put quoting, pipelines
or setup in a script. A failed, missing or timed-out command blocks with
`C1.acceptance`. Each command has a 120-second limit. Run repository code only
in a trusted checkout or an isolated CI worker with minimal permissions.

`c-lean change show add-invoices` displays the command alongside the requirement.
Changing an ID, description, verification type or command invalidates approval.
The full check and `--stage rules` run tests after the record passes C1, including
with saved evidence in local approval mode. A plain sentence still works as a
review reminder and existing sentence-only approvals remain valid.

## Verified GitHub approvals

To require independent review on github.com, add a policy to `gate.yaml` on
the protected target branch. Use the actual repository and individual GitHub
logins. Reviewers must be distinct and separate from `implementers`.

```yaml
approvals:
  repository: owner/project
  reviewers: [alice, bob]
  required: 1
```

1. The proposal reviewer signs in with `gh auth login`, reads the record and runs
   `c-lean change approve <id>`. The gate gets the reviewer's GitHub login from
   `gh api user`. Commit the record before starting implementation.
2. Open a pull request. The named reviewer must approve its latest commit on
   GitHub. Increase `required` for additional reviewers. The count includes the
   named reviewer. The PR author and bot accounts cannot contribute. For each
   reviewer the latest decision counts, so a dismissal or request for changes
   cancels an earlier approval. Comments alone do not change a decision.
3. Run `CLEAN_PR_NUMBER=42 c-lean check --base origin/main` in a clean checkout
   of the PR head, after fetching the target branch. Use the correct PR number
   and target ref. The gate checks the repository, open state, head SHA and
   target SHA against GitHub. The target tip supplies the reviewer policy even
   if the PR removes or weakens it. When first enabling review, the proposed
   policy applies if the target has none.

Use a current GitHub CLI with `gh api --paginate --slurp`. Missing credentials,
unavailable review data and stale approvals prevent a pass. A new commit needs
fresh review. The full gate and the rules stage require online verification.
Other stages can still provide early feedback. The local approval entry records
the proposal. GitHub independently establishes who reviewed the finished code.

### CI and branch protection

New projects get a workflow from `c-lean init`. For an existing workflow, run
on `pull_request` and `pull_request_review` (submitted, edited and dismissed).
Grant only `contents: read` and `pull-requests: read`. Check out
`${{ github.event.pull_request.head.sha }}` with `fetch-depth: 0` and
`persist-credentials: false`. Use the following step after installing C-Lean.

```yaml
- run: c-lean check --base "$CLEAN_BASE"
  env:
    CLEAN_BASE: ${{ github.event.pull_request.base.sha }}
    CLEAN_PR_NUMBER: ${{ github.event.pull_request.number }}
    CLEAN_GITHUB_TOKEN: ${{ github.token }}
```

C-Lean forwards this dedicated credential only to its GitHub CLI calls. Avoid
other credentials in the job. Protect the target branch in GitHub, require the
gate and PR reviews, dismiss stale approvals, and require code owner review for
policy and workflow files. Restrict direct pushes and pin actions to trusted
revisions. C-Lean does not change repository settings. `init` keeps existing
workflows and CODEOWNERS files.

## Dependencies without calls

An import can couple two components even when it never invokes a function.
For example, adding `import "../pay/register"` in the invoice app creates an
`app → pay` dependency if that file resolves locally. If this is the first
such dependency, the proposal must declare it in `delta.add` and the model must
allow it. Removing the last dependency requires `delta.remove`. Adding another
call across an existing edge leaves the component graph unchanged.

Python static imports, TypeScript literal imports and re-exports, and resolvable
C# using directives contribute to this check. Computed module names and ambiguous
namespace imports can remain unresolved. The [native contract](../spec/native-contract.md)
describes the language-specific limits.

## Failures

Every failure says where and what. A finding prints its severity, rule and
`file:line`, then what is wrong with the measured value and the limit and what to do,
then the offending source line. A file the gate cannot use fails with
`<file>:<line>:<column>: <reason>`. Nothing fails with a stack trace or a bare exit code.

## Teaching the agent, and what it costs

The agent should meet the rules before and while it writes, not at merge.

- **Instructions.** `c-lean init` writes a section into `CLAUDE.md` (Claude Code) and
  `AGENTS.md` (OpenCode), generated from `gate.yaml` and `architecture.yaml`: how to
  work, every rule with this repository's limit, the components and their allowed edges.
  `c-lean instructions` rebuilds it in both after the configuration changes. Only the
  section between the `gate:begin` and `gate:end` markers is replaced.
- **Feedback on every edit.** `c-lean init` installs an agent hook that runs `c-lean hook`
  after each edit: for Claude Code in `.claude/settings.json`, for OpenCode as the plugin
  `.opencode/plugins/c-lean.js`. It checks the edited file with that language's rules and
  hands the findings straight back to the agent (well under a second on the sample
  repositories). `c-lean check --file <path>` is the same check by hand.
- **A limit on thrashing.** A finding that is still there after three edits of the file
  comes back with the instruction to stop and run `c-lean conflict`.
- **Measurement.** Every check appends a line to `.gate/log/checks.jsonl`. `c-lean stats`
  prints the number and duration of full and per-file checks, which rules stopped the
  most checks, and per branch how many edits were stopped. A rule that costs more
  iterations than it is worth goes back to report level in `gate.yaml`.

The hook gives fast feedback only; if the gate fails inside the hook the edit is not
held up. CI is the gate.

## Project test commands

The default local workflow uses C-Lean, Git, each language's toolchain and the
project's own test commands. Verified reviews also require the GitHub CLI. It does not call Stryker, mutmut, a coverage tool,
an OpenTelemetry SDK, ESLint or an indexer.

```yaml
tests:
  commands:        # must write JUnit XML (or TRX) to $GATE_JUNIT; should honour $GATE_TEST_FILES
    python: "gate-python unittest"
    typescript: "node --experimental-strip-types --test --test-reporter=junit --test-reporter-destination=$GATE_JUNIT ${GATE_TEST_FILES:-tests/*.test.ts}"
    csharp: "dotnet test tests/Shop.Tests${GATE_BUILT:+/bin/Debug/net10.0/Shop.Tests.dll} --logger \"trx;LogFileName=$GATE_JUNIT\""
  setup:           # once per fresh checkout
    csharp: "dotnet restore tests/Shop.Tests"
```

With a test command set, `c-lean check` works in throwaway checkouts of the base and the
head. It runs the suite on both, asks the native package for the mutants of the changed
lines (`gate-<language> mutants`), runs the tests that reach the changed code once per
mutant, then instruments the code (`gate-<language> instrument`) and runs the suite once
more to record which component calls which. `c-lean tests nightly` does the same for the
whole code and writes the kill matrix that `c-lean tests prune` reads. Candidates are
for review, never automatic deletion. New tests with no unique mutant kill are advisory
by default (`tests.redundancy: report`); `block` enables strict admission. See
[the theory and limits](theory.md#treat-mutation-evidence-as-evidence).

The suite command must write JUnit XML or TRX to `$GATE_JUNIT`. If it exits
unsuccessfully without reporting a failed test, the gate returns a tooling error
(exit 2). A reported test failure on the head blocks the change under `C4.failing`.

Each package compiles all mutants into the checkout behind a switch (`GATE_MUTANT`), so
the core builds once, with tracing in the same build, and then runs one test process
per mutant in parallel without rebuilding. Four things keep that fast:

- The suite run reports which mutants any test reaches. A mutant no test reaches is
  recorded as not covered and is not run.
- Each mutant's run gets the tests that reach the mutated function, as files in
  `$GATE_TEST_FILES` and as `|`-separated names in `$GATE_TESTS`.
- `$GATE_BUILT` is set for every run after the first, so a test command can skip its
  build. For .NET, running the built test assembly directly, as above, is about a third
  cheaper per mutant than `dotnet test --no-build`.
- The checkouts of the base and the head are kept between runs (in the temp directory),
  so build outputs are reused, and base and head are processed concurrently.

Measured on a 4-core machine, on the sample repositories used to test the loop:

| Change | Time |
| --- | --- |
| Python, 2 mutants | 1.6 s |
| TypeScript, 2 mutants | 3.3 s |
| C#, 2 mutants | 9 to 10 s (30 s before switching) |
| C#, 82 mutants, 62 of them reached | 32 to 37 s (about 270 s before switching) |

What remains for C# is one cold build and the start-up of one test host per mutant,
about 0.35 s each on four cores.

`tools/judge` is the judge command for `c-lean judge mint`: it calls the Claude Messages
API with the Python standard library only and reads `ANTHROPIC_API_KEY`.
