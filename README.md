# C-Lean

A merge gate for code written by coding agents. It blocks a change that breaks a rule
in [`spec/spec.md`](spec/spec.md).

One native analyzer package per language writes findings, a dependency graph and
function units to `.gate/out/<language>/`. One core binary, `c-lean`, reads those files
and the protected files, runs the six contracts, and decides the exit code.

## Install

One command installs the gate and the package of every language whose toolchain is on
the machine:

```sh
curl -fsSL https://raw.githubusercontent.com/mrrasmussendk/C-lean/main/install.sh | sh
```

or, from a clone (needed while the repository is private): `./install.sh`.

It needs git. The core runs on the .NET SDK 10 or later: when the machine has none, the
installer downloads one into `~/.gate/.dotnet` (no root, about 600 MB, needs bash and curl
or wget) and the commands use that copy; `GATE_DOTNET=system` turns the download off. Node 22 and Python 3.12 are needed only for
the TypeScript and Python packages; a missing one is skipped with a note. The gate goes
to `~/.gate`, the commands (`c-lean`, `gate-csharp`, `gate-typescript`, `gate-python`) to
`~/.local/bin`. The old name `gate` is installed too and runs the same program, so
hooks and workflows written before the rename keep working. Run the same command again
to update. `GATE_HOME`, `GATE_BIN` and
`GATE_REF` change the place and the version. Linux and macOS; on Windows use WSL.

### As .NET tools

The core and the C# package are also .NET console tools. From a clone, with the .NET 10
SDK:

```sh
dotnet pack core/src/Gate -c Release -o nupkg
dotnet pack packages/csharp/src/Gate.CSharp -c Release -o nupkg
dotnet tool install --global C-Lean --add-source nupkg          # the command: c-lean
dotnet tool install --global C-Lean.CSharp --add-source nupkg   # the command: gate-csharp
```

`c-lean` finds `gate-csharp` on the PATH. This way installs the C# package only; the
TypeScript and Python packages come with `install.sh`. To update, pack again and run
`dotnet tool update` with the same arguments.

Then, in the repository to be gated:

```sh
c-lean init
```

`c-lean init` ends with a checklist of what this repository still needs and the next
step to take; `c-lean` or `c-lean help` shows the same checklist under the list of commands:

```
Setup in this repository (3 of 5 done)
  [x] gate.yaml written
  [x] architecture.yaml drafted
  [x] inside a git repository
  [ ] test command set for each language   edit tests.commands in gate.yaml (csharp)
  [ ] first change described               c-lean change new <id>

Next step: edit tests.commands in gate.yaml (csharp)
```

In a terminal the gate also draws the name C-Lean, colours the checklist, and ends `c-lean check`
with a picture of a gate standing open or shut. A pipe, a CI log and an agent get plain
lines only, so nothing is spent on decoration there. `NO_COLOR` or `GATE_ART=0` turns it
off in a terminal; `GATE_ART=1` turns it on anywhere.

In GitHub Actions the gate installs itself as an action; `c-lean init` writes this workflow:

```yaml
- uses: actions/checkout@v4
  with:
    fetch-depth: 0
- uses: mrrasmussendk/C-lean@main
- run: c-lean check --base "origin/${{ github.base_ref }}"
```

## Layout

| Path | What it is |
| --- | --- |
| `spec/spec.md` | The specification |
| `spec/rules.yaml` | The rule table, machine-readable: ID, definition sentence, default, severity, owner |
| `spec/native-contract.md` | What the spec leaves open, pinned: CLI, outputs, symbol IDs, suppression form, fixture layout |
| `spec/schemas/` | JSON schemas for `graph.json` and `units.json` |
| `core/` | The core, in C#: contracts C1 to C6, the diff-scoped rules, the CLI |
| `packages/<language>/` | The native packages: `csharp`, `typescript`, `python` |
| `corpus/cases/` | Language-neutral conformance cases, one file per rule |
| `corpus/fixtures/<language>/` | One fixture per case per language, with its expected findings |
| `corpus/contract/` | Fixture changes with the expected verdict of the core |
| `harness/` | The corpus harness |
| `tools/selfhost` | Runs every part of the gate through its own language's package |

## Build and check

```sh
dotnet build core -c Release          # the core: core/bin/gate, installed as c-lean
(cd packages/typescript && npm ci && npm run build)
harness/bin/gate-corpus core          # contract suite, and `c-lean explain` against spec/rules.yaml
harness/bin/gate-corpus python        # a native package against the corpus (also: csharp, typescript)
                                      # the C# package builds itself on first use
tools/selfhost                        # the gate obeys the gate
```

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
stages `rules`, `fitness`, `delta`, `tests`, `trace` and `judge`. `--stage <name>` runs one.
`--offline` skips git and the native packages and decides on the files already in
`.gate/` (this is how the contract suite runs).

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

## Where rules are decided

A rule that can be decided from one snapshot of one language's code lives in the
native package. A rule that needs the base and the head of a change, the change
record, or the merged graph lives in the core: DU01, TS03, FR01, FR03, FR04, HD02,
HD03. `spec/rules.yaml` records the owner of each rule.

## Reading the configuration

A rule ID such as `DC03` says nothing on its own, so the configuration spells each rule
out. `c-lean init` writes every rule into `gate.yaml` under a line that says what it asks
for, grouped as in the spec and set to its default:

```yaml
rules:

  # ---- Size and shape ----
  # Function body SLOC must not exceed the limit
  SZ01: {limit: 30, severity: block}
  # Cognitive complexity of a function must not exceed the limit
  SZ02: {limit: 15, severity: block}
```

To change a rule, edit its line. In a repository whose `gate.yaml` was written before
this, or at any time, `c-lean rules` prints the same list as a table with the limit and
severity that apply now, and marks every rule that differs from its default:

```
Size and shape
  SZ01  block   limit 40   Function body SLOC must not exceed the limit  (changed in gate.yaml)
  SZ06  off     limit 120  A source line must not exceed the limit in characters  (changed in gate.yaml)
```

`c-lean init` never rewrites an existing `gate.yaml`; a rule that is not listed there keeps
its default.

## Adding your own rules

A repository adds rules as plugins: one file per rule in `.gate/rules/`, named after the
rule ID. `c-lean rule new NO-TODO` writes a complete, commented file that is switched off
until you edit it. There are two kinds.

A **pattern rule** matches a regular expression against each line:

```yaml
id: NO-TODO
definition: A comment must not hold a TODO
severity: block                      # block, warn, report or off
files: ["**/*.cs", "**/*.ts", "**/*.py"]
pattern: '\bTODO\b'
message: this line holds a TODO
fix: Do the work now, or file it where work is tracked and delete the comment.
```

A **command rule** runs a program of yours, in any language, for what a pattern cannot
express:

```yaml
id: NO-CONSOLE
definition: Production code must not write to the console directly
severity: warn
files: ["**/*.cs"]
command: tools/no-console
fix: Pass in a writer and write to that.
```

The command runs in the repository root. It reads the files to judge from standard
input, one per line, prints `path:line: message` for each violation, and exits 0 or 1.
Any other exit code, or a line in another form, fails the gate and says which.

What holds for both:

- A custom rule is judged on the lines a change touches, so adding one never floods an
  existing codebase with findings. It runs in `c-lean check`, not in the check after
  each edit.
- A finding reads like any other: rule ID, the message, the fix, and the source line.
- `c-lean rules` lists the rules of the repository, `c-lean explain <ID>` explains one,
  and the section `c-lean init` writes to `CLAUDE.md` and `AGENTS.md` tells the agent about them.
- Files and folders in `.c-leanignore` and `paths.excluded` are left alone.
- The ID is capital letters, digits and hyphens, and cannot be the ID of a built-in rule.
  A file that is incomplete or wrong fails the gate with the reason.
- `.gate/` is a protected path, so a human adds and changes rules, and the implementer
  cannot.

## Adding your own fitness functions

A rule judges lines. A fitness function judges the whole code with one number: the size
of a bundle, the count of dependency cycles, the seconds a build takes, the share of
public functions with a test. A repository adds them as plugins too: one file per
function in `.gate/fitness/`, named after its ID. `c-lean fitness new BUNDLE-SIZE` writes
a complete, commented file that is switched off until you edit it.

```yaml
id: BUNDLE-SIZE
definition: The web bundle must stay under 500 kB
severity: block                      # block, warn, report or off
command: tools/bundle-size           # prints the measurement as the last line of its output
unit: kB
max: 500
fix: Load the heavy dependency on demand, or drop it.
```

The command is a program of yours, in any language. It runs in the repository root, exits
0 and prints a number as the last line of its output; what it prints before that is
ignored, so it can build first. Any other exit code, or a last line that is not a number,
fails the gate and says which.

The number is held to at least one of three limits:

| Key | The measurement must |
| --- | --- |
| `max: 500` | not be above 500 |
| `min: 80` | not be below 80 |
| `ratchet: down` | not be above what the base of the change measures. `ratchet: up`: not below it |

A ratchet needs no agreed number: it holds the line where the code is now. `c-lean check`
runs the command in its checkout of the base as well and compares the two. A base that
cannot be measured, because the command is new or fails there, is not compared.

```yaml
id: TODO-COUNT
definition: The number of TODO comments must not grow
severity: block
command: tools/count-todos
unit: comments
ratchet: down
fix: Do the work a TODO names, or file it where work is tracked and delete the comment.
```

```
block TODO-COUNT .gate/fitness/TODO-COUNT.yaml
    TODO-COUNT: measured 14 comments, worse than the 12 comments measured on the base of the
    change (`ratchet: down`: the number may only go down or stay). Do the work a TODO names, ...
```

What else holds:

- A fitness function is measured in `c-lean check` (stage `fitness`), not in the check after
  each edit. `files: ["web/**"]` measures it only when the change touches such a file;
  `timeout_seconds` stops a command that hangs (300 without it).
- When the limit holds, the measurement is still printed, at report level, so the number
  is on every check for whoever watches the trend.
- `c-lean fitness` measures every function now and exits 1 when one breaks its fixed limit.
  `c-lean rules` lists them, `c-lean explain <ID>` explains one, and the section in
  `CLAUDE.md` and `AGENTS.md` tells the agent about them.
- A warn-level finding is acknowledged in `.gate/acks.yaml` like any other; the
  acknowledgement names the measured value, so a worse one needs a new one.
- The ID follows the rule for rule IDs, and cannot be the ID of a rule.
- `.gate/` is a protected path, so a human sets the limits, and the implementer cannot.

## Opting out of a rule

Every rule can be switched off on its own in `gate.yaml`, next to the limit and severity
it can already be given:

```yaml
rules:
  SZ06: {severity: off}       # not enforced at all
  SZ01: {limit: 40}           # a different limit
  DC03: {severity: report}    # recorded, never stops a change
```

A rule that is off produces no findings, in `c-lean check`, in the check after each edit
and in the rule table written to `CLAUDE.md` and `AGENTS.md`. `gate.yaml` is a protected file, so a human
decides this and the implementer cannot. The contracts C1 to C6 are not rules and cannot
be switched off. `c-lean explain <rule ID>` says what a rule asks for before you decide.

## Excluding folders

Folders and files the gate should leave alone go under `paths.excluded` in `gate.yaml`:

```yaml
paths:
  excluded: [legacy, "src/Migrations", "**/vendor", "**/*.designer.cs"]
```

The same entries can go in an ignore file instead, `.c-leanignore` next to `gate.yaml`,
one per line like a `.gitignore`; the two lists add up:

```
# Code the gate leaves alone.
legacy/
src/Migrations
**/vendor
**/*.designer.cs
```

Blank lines and lines that start with `#` are skipped. There is no negation with `!`.
`c-lean init` writes an empty one with examples.

An entry stands for itself and for everything under it, so `legacy`, `legacy/` and
`legacy/**` mean the same; `**/vendor` matches a `vendor` folder at any depth. Excluded
code produces no findings and is left out of the dependency graph and the duplicate
search, exactly like generated code. It is still compiled, so the rest of the code can
use it. `gate.yaml` and `.c-leanignore` are protected files, so a human decides what is
excluded.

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
whole code and writes the kill matrix that `c-lean tests prune` reads.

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

## State

Built and checked:

- The core and its 77 contract fixtures.
- The three native packages, each passing all 190 corpus cases and its own checks of
  `mutants` and `instrument`.
- Self-hosting of the core, the harness and each package, with no suppression and no
  baseline.
- The whole loop on a small repository in each language: suite, mutants, surviving
  mutant reported, traced edge recorded.
- A change proposed by the implementer identity and approved by a human, and a ratchet
  measured on the base and the head, on a small Python repository.

Not built, and why:

- A Roslyn `DiagnosticAnalyzer` host, an ESLint plugin and SCIP input. Each is a way
  to plug into another tool; the rules run through the `gate-<language>` commands.
- Checking the gate's own tests under C4. The gate's code is checked by the corpus,
  the contract suite and the package checks, which are not unit tests with a kill matrix.

Not verified: `tools/judge` against the real API (it was run against a local stub), and
the OpenCode plugin inside OpenCode (it was run under Node with the events the plugin
types of OpenCode 1 and OpenCode 2 describe; one file serves both, from OpenCode 1.4 on).

[`spec/amendments.md`](spec/amendments.md) lists where self-hosting argued against a
rule, and where the three packages read a rule differently.
