# Working on a change

[Back to the overview](../README.md) · [CLI reference](cli.md)

## Using the gate in a repository

```sh
c-lean init                             # gate.yaml, a drafted architecture.yaml, CI job, hooks
c-lean change new add-invoices          # fill in changes/add-invoices.yaml and commit it alone
c-lean change list                      # check which records need approval, if any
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

The default policy protects the following files. The implementer may create the record for the current change.

| File | Content |
| --- | --- |
| `gate.yaml` | Languages, implementer identities, approval policy, thresholds, protected paths |
| `architecture.yaml` | Components, path globs, allowed edges, effect components, boundaries |
| `changes/<id>.yaml` | One record per change (C1), with an optional approval digest |
| `.gate/baseline.yaml` | Fingerprints of accepted existing violations: reported, not enforced |
| `.gate/acks.yaml` | Fingerprints of acknowledged warn-level findings |
| `.gate/mutation-ignore.yaml`, `.gate/mutation-waivers.yaml` | C4 ignore list and human waivers |
| `gate.lock` | Pass verdicts of the judge (C5) |
| `CLAUDE.md`, `AGENTS.md`, `.claude/` settings and hooks, `.opencode/plugins/**` | What the agent is told, and the hooks that check it |

### Who counts as the implementer

A commit is the implementer's when an entry of `implementers` appears in its author name,
its author address or a `Co-authored-by` trailer. The match is case-sensitive.

| Commit | Touches a protected file |
| --- | --- |
| Your name, no trailer | Allowed |
| Your name, with a listed agent's trailer | Blocked by `HD02` |
| A listed agent's name | Blocked by `HD02` |

New configurations list `noreply@anthropic.com`, the address Claude Code signs with. Add the
one your agent uses. If an agent helps you edit a protected file, review the edit and commit
it yourself, without the trailer.

**Git metadata is a convention, not proof.** An agent that commits under your name without a
trailer is not recognised. To enforce ownership, name owners for the protected paths in
`.github/CODEOWNERS` and require their review on the target branch, or use
[verified GitHub approvals](#verified-github-approvals).

Repositories set up before 0.5.0 keep their lists. See
[how to update one](installation.md#update-a-repository-to-050).

## Choose whether to require human approval

**The default is off.** Commit one record before the first implementation commit.
Include one reason, who asked for the change, acceptance criteria, component edges,
and any existing tests the change will modify or delete. Use `tests.delete` for a
deletion. A `tests.modify` entry only permits an edit.

The repository owner can change this top-level setting in `gate.yaml`. Local
approval relies on Git metadata, which cannot authenticate a reviewer. An explicit
[GitHub review policy](#verified-github-approvals) always requires approval, even
when this flag is false. Remove that policy on the protected branch to opt out.

```yaml
require_human_approval: false
```

- **`false` or omitted** lets the implementer start after committing the record. An
  approval is optional. Missing, stale or invalid approval metadata does not block C1.
- **`true`** makes the record a proposal until someone outside `implementers` approves
  it and commits the approval. Run the following before implementation.

  ```sh
  c-lean change list
  c-lean change show add-invoices
  c-lean change approve add-invoices
  git add changes/add-invoices.yaml
  git commit -m "Approve add-invoices"
  ```

**When upgrading**, set the flag to `true` to retain mandatory approval. Run
`c-lean instructions` after upgrading or switching modes to refresh both `AGENTS.md`
and `CLAUDE.md`. Commit the configuration and refreshed instructions together.

In both modes, `change approve` is reserved for non-implementers. In required mode,
the gate checks the approver and the last commit that touched the record
(`C1.approval`). Changing the signed fields invalidates the digest (`C1.edited`).
Commit any new approval before the first implementation commit (`C2.order`).

Switching modes leaves protected paths, warning acknowledgements and conflicts
unchanged. Online checks use the base checkout to distinguish a new record from
an edit to an existing one. Offline evidence has no base checkout for that comparison.

## Executable acceptance criteria

A change can combine automated checks and human judgment. For example, put the
following in `changes/add-invoices.yaml` before implementation.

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
with saved evidence when verified GitHub reviews are disabled. By default, these
commands run without a human approving them. A plain sentence still works as a
review reminder and existing sentence-only approvals remain valid.

## Let c-lean run the agent

This is an option, not the normal way to work: start with the [agent hooks](#agent-hooks).
Use it when you want to approve the checks before the work starts, or when what earlier
changes did has to keep working. One agent writes the checks and another does the work, so
expect at least twice the tokens. The checks share the agent's reading of the task: they
prove that the work fits that reading, not that the reading is right.

`c-lean run` starts a coding agent, checks the result itself, and sends the agent back
with the real errors until everything holds. The loop uses only the agent's command
line, so it is the same for Claude Code, Codex and OpenCode. Install the agent and log
in to it first.

```sh
c-lean run add-invoices --agent claude --budget 5
```

It works from the change record. At least one acceptance criterion needs a `test`
verification, and the record and its checks have to be committed. Then:

1. **Every check runs before the work, and has to fail.** One that already passes proves
   nothing, so the run stops before an agent is paid. Say `before: pass` for a check that
   guards something that works already:

   ```yaml
   - id: old-totals
     description: Existing invoices keep their totals.
     verification: {type: test, command: tools/verify-old-totals, before: pass}
   ```

2. **The agent works.** It gets the criteria, and the text of `--task <path>` if there is one.
3. **c-lean runs the checks,** also those of earlier changes. What the agent says about its work does not count. Once the
   checks pass, the code rules are checked on the changed files too.
4. **What is still open goes back to the agent,** in the same session, up to `--rounds` times.

The agent may not change the record, the protected files, or the files a check consists of:
those its command names, those in a test directory it names, and everything in
`checks/<id>/`. While one of them differs,
the checks do not count. A script that a check calls indirectly is not covered. Do not name
a file in a command that the work has to change; put the check in a script of its own.

### What earlier changes checked

The checks in every other committed record under `changes/` run as well. Those that pass before
the work have to pass after it, and the agent may not change their files. One that already fails
is listed and does not count. If the new change makes an earlier check wrong on purpose, say so
in its record. The approval covers it, and later changes leave that check out too:

```yaml
replaces:
  - check: add-invoices/total
    because: Totals are now shown without tax.
```

If the agent finds such a conflict during the work, it files it and the run stops for you.
The checks run one after another in every round, so keep them quick.

### Have the checks written

```sh
c-lean plan add-invoices --task task.md --agent claude
```

An agent reads the task and writes `changes/add-invoices.yaml` and the checks in
`checks/add-invoices/`. It may write nothing else. c-lean runs each check and sends the agent
back while one passes before the work, unless it says `before: pass`, or cannot be started.
It is shown the checks of earlier changes and names those the task makes wrong under `replaces`.

Where the task can be read in two ways, or an example contradicts its rules, the record gets a
sentence that starts with `Unclear:` instead of a check. `c-lean plan` prints these first, and
`c-lean run` does not start before you replace each with what must hold. `--agent-decides` leaves
them to the agent.

Failing is not proof that a check is right: read them, correct them and commit them before
`c-lean run`. The options are those of `run`, and an existing committed record is never changed.

With `--scenarios`, every criterion has to be a scenario with a check. Where the task can be
read in two ways, the agent chooses one and says so in `assumes`, instead of leaving an
`Unclear:` sentence. A wrong choice is then enforced too, so read those first.

```yaml
acceptance:
  - id: missing-column
    given: a CSV file without the column price
    when: the report is made
    then: the exit code is 3
    assumes: the column is required; the task could also mean that it counts as empty
    verification: {type: test, command: python3 checks/add-invoices/missing_column.py}
```

### How a run ends

| Exit code | Meaning |
| --- | --- |
| 0 | Everything holds. Criteria for a person are listed; nothing is committed |
| 1 | Not done: the rounds or the budget are used up, the agent failed, or a check proves nothing |
| 2 | The run could not start or c-lean failed |
| 3 | The agent filed a conflict that waits for you |

The state is in `.gate/edit/runs/<id>.json`, not in the agent's session. The same command
goes on after an interruption, also with another agent. The budget and the rounds then
start anew.

By default the agent may edit files, and its own settings decide what else it may do. An
agent that has to ask for permission is refused, because nobody is there to answer.
`--full-access` removes that limit; use it only in a container. The checks run with your own
permissions and execute what the agent wrote, so run this only where you would run that code.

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

Python static imports, JavaScript and TypeScript literal imports, re-exports,
and resolvable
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
- **Feedback while it works.** `c-lean init` installs [agent hooks](#agent-hooks) that hand
  findings straight back to the agent.
- **A limit on thrashing.** A finding that is still there after three edits of the file
  comes back with the `c-lean conflict` command for that rule and file.
- **Measurement.** Every check appends a line to `.gate/log/checks.jsonl`, with the
  session, attempt, agent, model and C-Lean version. A runner can name them in
  `GATE_SESSION`, `GATE_ATTEMPT`, `GATE_AGENT` and `GATE_MODEL`. `c-lean stats`
  prints the number and duration of full, per-file and finish checks, which rules stopped the
  most checks, and per branch how many edits were stopped. A rule that costs more
  iterations than it is worth goes back to report level in `gate.yaml`.

### Agent hooks

| When | What happens | Claude Code | OpenCode |
| --- | --- | --- | --- |
| Before an edit with the agent's edit tool | An edit of a `protected` path is refused | Yes | Yes |
| After that edit | The edited file is checked | Yes | Yes |
| When the agent finishes | Every file that differs from the default branch on `origin`, committed or not, is checked | Yes | OpenCode 1, not with `opencode run` |
| At the same moment | The change is checked against `architecture.yaml`: layout, files in no component, forbidden dependencies | Yes | As above |
| When a session starts | The base is analyzed and its tests run, in the background | Yes | No |
| After a commit | Its tests and mutants run in the background. The agent is woken only by a finding that will block | Yes | No |
| Before a read or edit, and after a compaction | With `guidance: scoped`, the agent is told what concerns the file | Yes | No |

Both run `c-lean hook`, installed in `.claude/settings.json` and
`.opencode/plugins/c-lean.js`. `init` adds the hooks to an existing `settings.json` and
keeps the rest. If it cannot merge the file, for example because it contains comments, it
leaves the file alone and prints the hooks to add.

```yaml
hooks:
  finish_attempts: 5   # 0 never holds the agent up
  guidance: full       # or scoped
  ahead: true          # false runs no tests in the background
```

- **Files written through the shell** are not seen by the edit checks, and some agents write
  most of their code that way. The finish check covers their findings, and `HD02` in CI
  covers protected paths.
- **In OpenCode the finish check needs the terminal app or the server** of OpenCode 1. The
  plugin sends the findings as a new message, with the same agent and model. An agent you
  stopped yourself is left alone. `opencode run` exits before the agent can go on, and
  OpenCode 2 does not tell a plugin that the agent has finished. There, run
  `c-lean check --file <path>` yourself, or use `c-lean run --agent opencode`, which checks
  the changed files and the structure after every round.
- **The structure is checked at the finish**, not after each edit, because the next edit may
  complete it. The agent is told about its own files outside the [layout](extensions.md#project-structure)
  or outside every component, required parts that are missing, and dependencies the change
  adds that `edges` does not allow. Forbidden dependencies and misplaced files that were
  there before do not hold it up. An allowed dependency that no change record declares still
  passes here and blocks in the full check.
- **Subagents are checked too**, after each edit, in both. The finish check runs when the main
  agent finishes, and covers what they wrote.
- **The agent may write its own change record**, one the default branch does not have.
  Every other protected path is refused, also when you asked for the edit: make it yourself.
- **The finish check holds the agent up** until no finding stops it. It lets go after
  `finish_attempts` tries, or when the same findings have come back twice running, and
  Claude Code or OpenCode then shows you how many are left. Without a known branch on `origin`, only
  files that differ from `HEAD` are checked. Claude Code has a cap of its own: eight
  continuations in a row without a tool call.
- **A conflict excuses one rule in one file.** After
  `c-lean conflict "<why>" --rule SZ04 --file src/handler.py` the hooks report that finding
  without stopping on it, and keep enforcing the rest. A conflict without `--rule` and
  `--file` is about the whole task and excuses nothing in the hooks. Either kind makes the
  full check exit 3, so the change still waits for a human.
- **Scoped guidance is an experiment.** `CLAUDE.md` then keeps the workflow and the rules
  but not the components. The hook gives the component, its edges and the change record
  when the agent first opens a file there. Run `c-lean instructions` after switching.
  `AGENTS.md` always holds everything.
- **After an edit and at the finish, only native rules run.** Repository rules, contracts, fitness functions
  and acceptance checks wait for the full check. Tests and mutants run after each commit.
- **The background check works on a copy of the commit**, at low priority, so edits in progress do not
  disturb it. A newer commit stops the check of the older one. It is left out when no branch on `origin` is
  known. With `claude -p` a background check that is still running when the agent ends is stopped, so
  the check at the end then does that work itself.
- **A call to something that does not exist yet waits for the finish check.** The function may
  be the agent's next edit. `c-lean check --file` does report it.
- **Hooks fail open.** If the gate itself fails inside a hook, the agent is not held up.
  CI is the gate.

The time per check grows with the project, because some rules read all of it. The Python
adapter judges only the edited files; the others analyze the whole project each time. On a
synthetic Python project with 1,000 files, analysis took 2.7 s after an edit and 12.0 s in
full. Run `c-lean stats` to see the cost in yours.

If findings do not reach the agent, run `c-lean doctor`. It says when the Claude Code hooks
are missing and which agent files are unprotected.

## Project test commands

The default local workflow uses C-Lean, Git, each language's toolchain and the
project's own test commands. Verified reviews also require the GitHub CLI. It does not call Stryker, mutmut, a coverage tool,
an OpenTelemetry SDK, ESLint or an indexer.

```yaml
tests:
  commands:        # must write JUnit XML (or TRX) to $GATE_JUNIT; should honour $GATE_TEST_FILES
    python: "gate-python unittest"
    javascript: 'node --test --test-reporter=junit --test-reporter-destination="$GATE_JUNIT" ${GATE_TEST_FILES:-tests/*.test.js}'
    typescript: "node --experimental-strip-types --test --test-reporter=junit --test-reporter-destination=$GATE_JUNIT ${GATE_TEST_FILES:-tests/*.test.ts}"
    csharp: "dotnet test tests/Shop.Tests${GATE_BUILT:+/bin/Debug/net10.0/Shop.Tests.dll} --logger \"trx;LogFileName=$GATE_JUNIT\""
  setup:           # once per fresh checkout
    csharp: "dotnet restore tests/Shop.Tests"
```

### How `init` finds your tests

`c-lean init` writes these for you when it recognizes the runner:

| Project | Recognized by | Also set up |
| --- | --- | --- |
| Python | pytest in the project files or tests, else `unittest` | `uv sync` with a `uv.lock`; `PYTHONPATH=src` for a `src` directory; a `pip install` step in the CI job |
| JavaScript, TypeScript | `vitest`, `jest` with `jest-junit`, or `mocha` in the root `package.json`; a `node --test` script; tests that import `node:test` | The install command of your lock file |
| C# | Exactly one project with `Microsoft.NET.Test.Sdk` | `dotnet restore` |

For anything else it says what is missing. Set the command yourself, or fix what it names and run `c-lean init` again:
it fills in `tests.commands` while that is still `{}` and never replaces a command you set. Look at the CI job too if your
tests need more than packages, such as a database.

With a test command set, `c-lean check` works in throwaway checkouts of the base and the
head. The gate runs the unmodified suite on both revisions before generating mutants or
adding tracing. A suite that passes normally but fails
under instrumentation raises a tooling error.

The native package generates mutants for the changed lines. The gate collects call
traces and tests each reached mutant. `c-lean tests nightly` does the same for the
whole code and writes the kill matrix that `c-lean tests prune` reads. Candidates are
for review, never automatic deletion. By default
only this run looks for tests with no unique mutant kill; `tests.redundancy: block` makes every check do so.
A change with the reason `fix` runs the suite once more, with the head's test files on the code before the fix, and
reports `C4.regression` when no test fails there (`tests.regression`). See
[the theory and limits](theory.md#treat-mutation-evidence-as-evidence).

A mutant swaps an operator or a truth value, makes a condition false, removes a call whose result
nobody uses, or empties a returned value. [The contract](../spec/native-contract.md#mutants) lists them all. If one
kind asks for more than your project wants, name it in `.gate/mutation-ignore.yaml`:

```yaml
ignore:
  - {context: logging}
  - {context: guard}
  - {path: "scripts/**", mutator: CallStatement}
```

A changed line that no test reaches blocks too (`C4.uncovered`), because `c-lean init` writes `tests.uncovered: block` in `gate.yaml`.
Set it to `report` if your tests cannot run all of your code yet. Without the setting, C-Lean only reports the line.

For Python, `tests.mutants: thorough` in `gate.yaml` also changes numbers, texts, filters, single operands and calls such as `sorted`.
It finds more weak tests, and it also stops more correct code and takes longer: see [the benchmark](../bench/bugs/README.md#results).
It is off unless you set it.

Some mutants cannot be killed: `if weight > 20: fee += (weight - 20) * 5` gives the same fee with `>=`.
The code should not be bent for such a mutant. The finding names it, and a human accepts it:

```sh
c-lean tests waive 'shipping.py:15:15:EqualityOperator' --because "at 20 the surcharge is 0 either way"
git add .gate/mutation-waivers.yaml
```

Implementers are refused. The entry holds for that replacement on that source line, so other mutants
in the file still count, and changing the line ends it.

The suite command must write JUnit XML or TRX to `$GATE_JUNIT`. If it exits
unsuccessfully without reporting a failed test, the gate returns a tooling error
(exit 2). A reported test failure on the head blocks the change under `C4.failing`.

Each package compiles all mutants into the checkout behind a switch (`GATE_MUTANT`), so
the core can reuse one instrumented build for tracing and run one test process
per reached mutant. Workers take the next mutant as they finish, and the kill
matrix retains the original mutant order.

### What the mutation run costs

A full check runs the unmodified suite on the base and the head, the instrumented suite once, and then
the tests of each reached mutant. Three things keep the last part from growing with the project:

- **A change that is blocked already runs no mutants.** The native rules, the change record, the order of
  the commits, the architecture delta and the layout need no test. When one of them blocks, the check runs
  the unmodified suites only, reports `C4.deferred`, and exits 1. The next check without the block runs the
  mutants. `--keep-going` runs them at once. A selected `--stage` always collects everything.
- **A mutant stops when its outcome is settled.** With [isolated test files](#select-isolated-node-test-files)
  the gate runs the files in growing batches: first those that reached the mutant, the quickest first. A kill
  by a test the base already had settles the mutant, because then no new test can be the only one that kills it. A kill by new tests settles it
  once each new test that could gain from it is known to be the only killer of some other mutant.
  That holds with `tests.redundancy: warn` or `block`. By default any kill settles the mutant.
  Test files that the change itself touches run first, because they were written for the changed lines.
  `killedBy` lists the killers found until then. `c-lean tests nightly` still records all of them.
- **A mutant that changes nothing is not run.** The JavaScript and TypeScript packages note in the instrumented
  suite whether a mutant of an arithmetic or ordering operator ever changes the value of its expression. Only the
  isolated test files where it does are run. When there is none, the mutant has survived. The reason is in
  `selection.json`: make a test reach the value where the two differ, such as the exact boundary.
- **A mutant that hangs is stopped by the time of its own tests**: five times what the tests of the run took
  in the instrumented suite, plus 30 seconds.

Without isolated files each mutant runs the whole suite, so the time does grow with the project. Opt in
where the test files allow it.

The scheduler starts previous timeouts first, then the longest estimated runs.
It saves elapsed seconds and timeout flags in `mutation-times.json` next to
`mutation.json`. These hints affect scheduling only. They change neither
the timeout nor the test selection. Without timing history, the
scheduler uses timeout IDs from the last report and the instrumented durations
of any isolated files. You can delete the timing file at any time.

How much this comes to was measured on 102 bug-fix releases of 43 open-source Python packages. The changed
lines gave 485 mutants, about five per fix, and running them took 1,153 seconds of test time, against
217 seconds for one run of every suite. Before conditions, calls and returned values were included it was
199 mutants and 525 seconds. Submitted without its own tests, 51 of the fixes would be blocked, up
from 26. Submitted with them, 32 would still have a survivor to test or waive, up from 22.

### Results that are used again

`c-lean check` stores the results of the tests and mutants, and uses them again when nothing they were made
from has changed: the committed files, the base, `gate.yaml`, `architecture.yaml`, the ignore lists and the
installed gate, on the same day. The hook that runs after each commit stores them too. A check of a commit that is
being checked in the background waits for it and takes its results. What remains is the analysis of the rules:

| Project | Every check before | At the end, after the background check |
| --- | --- | --- |
| bleach | 14.1 s | 4.2 s |
| w3lib | 5.3 s | 1.4 s |
| webcolors | 3.6 s | 0.8 s |
| inflection | 3.7 s | 0.6 s |

- **Findings are never stored.** They are judged again each time, so an accepted mutant, an acknowledgement or a
  change record takes effect without running a test.
- **A run with a failed test is not stored**, because the failure may be a flaky one. A flaky test that passed
  is stored. `--fresh` runs everything.
- **Tests that depend on something outside the repository**, such as a service or an environment variable, are not
  seen by this. Use `--fresh` after changing it.
- **CI starts without stored results.** They are kept in the temporary directory, which the code under test can write to.
  Do not restore them in CI from a cache: a change could then bring its own results.

The processor count visible to .NET limits simultaneous mutant commands.
Set `DOTNET_PROCESSOR_COUNT` to a smaller value to limit CPU use, or to `1`
for serial runs. For isolated selections the gate reserves one processor per
selected file up to half the available processors, with a minimum of one.
This accounts for test commands that launch many files at once while allowing
two commands to make progress when the processor budget permits.

- The instrumented suite records component calls and reports which mutants any test
  reaches. If the reach file is empty, the gate runs all runnable mutants. Otherwise
  it records unreached mutants as `NoCoverage`. Subsequent switched runs set
  `GATE_TRACE=0` because the gate has already saved the suite trace.
- The gate computes graph-based selection once per source line and uses the same decision
  for `selection.json` and the test command. A complete, valid call graph can select
  files in `$GATE_TEST_FILES` and `|`-separated names in `$GATE_TESTS`. When the
  evidence is incomplete, the gate runs the full suite.
- `$GATE_BUILT` is set for switched mutant runs after tracing, so a test command can skip its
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

### Move production files

During `c-lean check`, Git pairs deleted and added files at 90% similarity or
higher. The gate narrows mutations only when both paths are regular files with
the same extension and mode, and the same adapter identifies each as a unique
production module in its revision.

- Identical Git blobs contribute no new mutation sites.
- For a move with edits, the filename must stay the same. The gate uses the
  added lines in the zero-context diff between the old and new contents.
  Without usable new-line ranges it keeps the full destination.
- Copies, new files, moves from tests into production, and unverified moves
  keep the ordinary changed-line scope.

Inspect `.gate/out/<language>/lines.yaml` for the ranges passed to the adapter.
An empty list selects no mutations. Both unmodified suites and the instrumented
head suite still run. Protected paths, test changes, and repository rules retain
the original change evidence, including both names. `c-lean tests nightly`
continues to mutate the whole project.

### Select isolated Node test files

For deterministic suites where each file runs in its own Node process and cannot
affect other files, a policy owner can opt in under the existing `tests` key.
Use the language key of your adapter. For example, a JavaScript project can use the following configuration.

```yaml
tests:
  isolated_files: [javascript]
  commands:
    javascript: 'node --test --test-reporter=junit --test-reporter-destination="$GATE_JUNIT" ${GATE_TEST_FILES:-tests/*.test.js}'
```

Both unmodified suites and the instrumented head suite still run in full. For
each reached switch the gate selects every file that hit it. `c-lean tests nightly` adds every test
file that directly or indirectly imports the changed module. The gate runs whole files,
until the outcome is [settled](#what-the-mutation-run-costs). Inspect `selection.json` for the
actual decisions. Missing file attribution, older helpers, or a JUnit reporter
without file paths cause a full-suite fallback.

Leave this off for suites with shared external state, variable test discovery,
or nondeterministic coverage. Before adopting it, compare `mutation.json` with
a full run on the same revision: every status must agree. For equal `killedBy` lists
compare two runs of `c-lean tests nightly`.

`tools/judge` is the judge command for `c-lean judge mint`: it calls the Claude Messages
API with the Python standard library only and reads `ANTHROPIC_API_KEY`.
