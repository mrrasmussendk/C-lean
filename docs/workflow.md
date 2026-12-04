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
   the change to, signs it with a digest of its fields, and names the edges that still have
   to go into `architecture.yaml`. The human commits the file.
3. **The agent implements.** `c-lean check` passes C1 only from here on.

```
$ c-lean change list
Change records in changes/: 3, of which 1 wait for a human
  add-invoices              proposed, waits for approval
  fix-rounding              approved by marc on 2026-11-30
  split-orders              approved by marc on 2026-12-01
```

What keeps the approval a human's:

- `c-lean change approve` refuses when git's `user.name` is listed under `implementers`.
- An approval block is text anyone could type, so it counts only when the last commit that
  changed the record is not an implementer's. A record the agent committed with an
  approval in it, forged or copied, is blocked (`C1.approval`).
- The digest covers every field. A record edited after approval is blocked (`C1.edited`)
  until it is approved again; the agent may withdraw the approval and propose anew.
- The record is the one protected path open to the implementer, and only the record of its
  own change: touching or deleting another one is still HD02.
- The record and its approval come before the first implementation commit (`C2.order`), so
  nothing is built on a proposal nobody has read.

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

## No other tools

The gate assumes nothing is installed besides itself, each language's own toolchain
and the project's own test command. It does not call Stryker, mutmut, a coverage tool,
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
