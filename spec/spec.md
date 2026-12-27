# Clean code gate specification

Nov 22, 2026 · @Marc Rasmussen

Implementation-aligned review: Dec 4, 2026. See [rule interactions](rule-interactions.md)
for explicit exemptions, joint cases, and limits of automated consistency checks.

## Scope and principles

The gate blocks a merge when a change breaks a rule in this spec. It is built as one native analyzer package per language plus one shared core binary, and it is aimed at code written by coding agents.

**In scope**

- Deterministic code rules (size, arguments, side effects, duplication, error handling, coupling, dead code, fragmentation).
- Six contracts: change record, architecture delta, trace check, test admission, verdict lockfile, hardening.
- An LLM judge for the questions no deterministic rule can answer. It is advisory until measured.

**Out of scope**

- Formatting and style.
- Formal verification.
- Rewriting rules that a mature linter already implements correctly. A native package may wrap an existing linter if the result passes the conformance corpus.

**Principles**

1. **Deterministic first.** A rule that can be decided from syntax or the semantic model is never given to the judge.
2. **One definition per rule.** Every rule has an ID, a language-neutral definition, a default threshold and a severity. Native packages implement the definition and add nothing.
3. **Signals constrain each other.** Size limits are checked against clone detection and fragmentation signals, declared edges against observed edges, test existence against mutant kills. Satisfying one by gaming it trips another.
4. **The implementer cannot edit the gate.** Config, baselines, the architecture model, ignore lists and the lockfile are read-only to whoever writes the change.
5. **There is a sanctioned exit.** An implementer that cannot satisfy the gate files a conflict and stops. It does not work around the rule.
6. **The gate obeys the gate.** Its own code passes blocking and warning rules without suppressions or a baseline; report-level rules remain advisory (see Self-hosting).

**Severity levels**

| Level | Effect |
| --- | --- |
| block | Fails the check; the change cannot merge |
| warn | Shown on the change; needs a human acknowledgement to merge |
| report | Recorded as a trend; never stops a change |
| off | The rule is not enforced; its findings are not written |

A new rule ships at report, and is promoted only after it has been measured on real changes. A stricter default is for new repositories: `c-lean init` writes it into `gate.yaml`, and an update never makes an existing repository stricter by itself.

A repository opts out of a rule by setting it to `off` in `gate.yaml`. Each rule is switched on its own, so opting out of one leaves the rest as they are. `gate.yaml` is a protected file: a human decides which rules a repository goes without, and the implementer cannot. The contracts C1 to C6 are not rule IDs and cannot be disabled with `rules.<ID>.severity`. Selected stages omit evaluations for diagnosis; they must not replace the complete CI check. C5 remains advisory, and C4 has an explicit missing-report policy.

**Assumptions made in this draft**

- Languages for the first release: C#, TypeScript and Python.
- The product is C-Lean and its CLI is `c-lean`. The config keeps its working name, `gate.yaml`, and the native packages theirs, `gate-<language>`.
- All thresholds are starting values and are configurable. The Basis column in the rule spec says which rest on evidence and which on taste.

## Architecture

Rules are implemented natively in each language's own analyzer framework. The six contracts are implemented once as pure calculations over collected evidence. Core collectors run the native adapters and repository commands, then read their interchange files.

```mermaid
flowchart LR
    Packages[Native language adapters] --> Evidence[Interchange files]
    Extensions[Repository commands] --> Collect[Core collectors]
    Evidence --> Collect
    Policy[Protected policy] --> Collect
    Collect --> Checks[Pure rules and contracts]
    Checks --> Decision[Findings and exit code]
```

Each native package writes its findings, graph, function units and test data to `.gate/out`. The core reads those files and the protected files, and decides the exit code.

| Lives in the native package | Lives in the core |
| --- | --- |
| The deterministic rules from the rule spec | Change record and architecture delta |
| Dependency graph extraction from the language's semantic model | Trace check |
| Normalized hashing of functions | Test admission and pruning |
| Running the language's mutation tool and test runner | Verdict lockfile and judge runner |
| Mapping code to components | Hardening, conflict handling and the exit code |

A native package may wrap an existing linter for a rule, provided the result passes the conformance corpus. It adds no rules of its own.

The gate bundles four language adapters.

| Language | Rules hosted in | Graph from | Mutation tool |
| --- | --- | --- | --- |
| C# | Command using Roslyn | The Roslyn semantic model | Built-in mutant generator |
| JavaScript | Shared TypeScript compiler API with JavaScript enabled | Inference and JSDoc annotations | Built-in mutant generator |
| TypeScript | Command using the TypeScript compiler API | The TypeScript type checker | Built-in mutant generator |
| Python | Standalone checker on the `ast` module | Annotated types and the package resolver | Built-in mutant generator |

JavaScript uses the same rule implementations as TypeScript. It needs no compiler configuration.
ER02 checks declared JSDoc types and reports disabled strict null checking when the project enables `checkJs`.

Python is dynamically typed, so its graph is only as complete as its type annotations. The Python package uses annotations and its own resolver; GR01 reports unresolved or untyped call targets. It does not invoke pyright or mypy. External adapters must meet the native contract.

## Rule spec

Each rule below has one definition; `rules.yaml` identifies whether the core or the native packages implement it. Basis says what the default rests on: **evidence** (a study supports it), **taste** (no empirical support found) or **design** (proposed here, not found in any existing tool).

A function means any named or anonymous callable with a body. SLOC means source lines excluding blank lines and comments. Production code excludes test projects and generated code.

### Size and shape

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| SZ01 | Function body SLOC must not exceed the limit | 30 | block | evidence: methods of 24 SLOC or fewer were less bug-prone in a study of 785,606 Java methods; 20 to 40 is the supported band |
| SZ02 | Cognitive complexity of a function must not exceed the limit | 15 | block | evidence: the only complexity metric with a published comprehension validation |
| SZ03 | Nesting depth of control structures in a function must not exceed the limit | 3 | block | taste |
| SZ04 | A function must not declare more parameters than the limit | 4 | block | taste |
| SZ05 | Type SLOC must not exceed the limit | 200 | warn | taste |
| SZ06 | A source line must not exceed the limit in characters | 120 | report | design: makes line packing visible while function size is constrained |

### Arguments

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| AR01 | Flag parameter: a boolean or enum parameter must not be the condition of a branch in the function body | on | block | taste |
| AR02 | Output parameter: a function must not return data by writing through a parameter. Exempt: the language's standard try-parse pattern | on | block | taste |

### Side effects

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| FX01 | Effect APIs (clock, file system, network, console, randomness, environment, mutable global state) may be called only inside components marked as effect components in the architecture model | on | block | design: replaces purity inference, which no C# tool does soundly |
| FX02 | Command-query separation: a function that returns a value must not assign to instance, static or module state | on | warn | design: heuristic, expect false positives on caches and builders |
| FX03 | A function must not mutate an object it received as an argument | on | warn | design: heuristic |

### Duplication

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| DU01 | A change must not introduce a statement sequence whose normalized hash equals another sequence in production code | 6 statements | block on new clones, report on existing | evidence: duplication is the dominant measured failure of unconstrained agent code |

### Error handling

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| ER01 | A catch block must not be empty and must not only log | on | block | taste |
| ER02 | Null must not be returned or passed where the type system can express absence. The language's strict null checking is enabled with its warnings as errors | on | block | taste |
| ER03 | A function with side effects must not signal failure through a boolean or integer return value | on | report | design: heuristic, needs measurement |

### Coupling

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| CP01 | Law of Demeter: a member-access chain must not pass through more than one behavioural object defined in the solution. Exempt: data records, standard-library types, fluent calls returning the receiver's type | 1 | warn | taste |

### Dead code

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| DC01 | A non-public symbol must be referenced by production code | on | block | taste |
| DC02 | Comments must not contain code | on | block | taste |
| DC03 | A numeric literal other than -1, 0 and 1 must be a named constant in production code | on | report | taste |

### Fragmentation

These are the brakes on the size rules. FR03 is measured per change, because absolute limits here are cheap to game.

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| FR01 | An abstraction with exactly one production implementation and exactly one production consumer must sit on a boundary declared in the architecture model | on | warn | design |
| FR02 | Pass-through: a function whose body is one call that forwards at least 80% of its parameters. Exempt: anonymous functions and direct effect-API wrappers in effect components | 80% | warn | design: the 80% test comes from a Rust crate, self-declared heuristic |
| FR03 | Extract balance: single-caller functions added minus single-caller functions removed in one change must not exceed the limit | 5 | warn | evidence: agents under refactoring pressure extracted 14 to 226 times more than they inlined |
| FR04 | Indirection depth: in-solution call frames from an entry point to the first effect call | 6 | report | design: needs measurement |

### Naming

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| NM01 | Glossary: an identifier must not use a word the glossary lists as a banned synonym of a domain term | on | warn | design |

### Tests

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| TS01 | A test must contain at least one assertion | on | block | taste |
| TS02 | A test must not assert only on values it configured a test double to return | on | block | design |
| TS03 | DU01 applied to test code | 4 statements | block | design |
| TS04 | A test must not assert only on constants, on a value compared with itself, or on a value merely being present | on | report | evidence: most agent-written test patches had weak or no explicit checks |
| TS05 | A test must not assert only on the calls its test doubles received | on | report | evidence: agents add mocks to tests more often than people do |
| TS06 | A test must not depend on the real clock, unseeded randomness, a remote host or a file it writes at a fixed path | on | report | design |

### Hardening

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| HD01 | An inline suppression must name the rule ID, a reason, an expiry date and an approver | on | block | design |
| HD02 | A change by the implementer must not touch a protected path | on | block | evidence: agents edit tests, baselines and configs to pass |
| HD03 | A change must not modify or delete existing tests unless its change record declares it | on | block | evidence: test modification was the main cheating method for some models |

### Graph completeness

| ID | Rule | Default | Severity | Basis |
| --- | --- | --- | --- | --- |
| GR01 | Every call target must resolve: annotate every parameter, and define or import what you call | on | block | design; Python only |

### Joint interpretation

[Rule interactions](rule-interactions.md) defines the relationships between these rules.
FR02's effect-wrapper exception makes FX01's boundary practical; anonymous callbacks
are exempt in all languages. Named constant tables satisfy DC03, also when their rows are records made by a constructor. Assertion helpers
in the same test file satisfy TS01. The neutral corpus records these interpretations.
A new rule or threshold can make a particular change infeasible; the policy owner
must resolve that conflict rather than asking the implementer to game another rule.

### Rules of a repository

A repository adds rules of its own, one file per rule in `.gate/rules/<ID>.yaml`. They are not part of this rule table and no native package implements them; the core runs them.

| Key | Meaning |
| --- | --- |
| `id` | The rule ID: capital letters, digits and hyphens. Equal to the file name, and not the ID of a rule in this spec |
| `definition` | One sentence: what the rule asks for |
| `severity` | block, warn, report or off |
| `files` | Globs of the files the rule applies to |
| `pattern` | A regular expression. A line it matches is a violation, reported with `message` |
| `message` | What is wrong with a line the pattern matches. Required with `pattern` |
| `command` | A program run in the repository root. It reads the files to judge from standard input, one per line, prints `path:line: message` per violation and exits 0 or 1 |
| `fix` | What to do about a finding |

Exactly one of `pattern` and `command` is given. A rule of a repository is judged on the lines the change touched, in files that are not excluded. A rule file that is incomplete, or a command that exits other than 0 or 1 or prints a line in another form, fails the gate (exit 2). `.gate/` is a protected path.

### Fitness functions of a repository

A repository adds fitness functions of its own, one file per function in `.gate/fitness/<ID>.yaml`. A rule judges the lines a change touched; a fitness function judges the whole code with one number. The core runs them, in the stage `fitness`.

| Key | Meaning |
| --- | --- |
| `id` | The ID, formed like a rule ID. Equal to the file name, and not the ID of a rule of this spec or of the repository |
| `definition` | One sentence: what must hold |
| `severity` | block, warn, report or off |
| `command` | A program, run in the repository root. It exits 0 and prints the measurement, a number, as the last line of its output |
| `max`, `min` | Fixed limits: the measurement must not be above `max`, and not below `min` |
| `ratchet` | `down`: the measurement must not be above the measurement of the base of the change. `up`: not below it |
| `unit` | What the number counts, for the report. Optional |
| `files` | Globs. The function is measured only when the change touches a matching file. Optional |
| `timeout_seconds` | The command is stopped after this long. Default 300 |
| `fix` | What to do when a limit is broken |

At least one of `max`, `min` and `ratchet` is given. Present numeric fields must be finite scalar numbers; `min` cannot exceed `max`. Measurements and their fingerprints preserve numeric precision. For a ratchet the command is also run in a checkout of the base; a base in which it does not exit 0 and print a number is not compared. A broken limit is a finding at the function's severity; a limit that holds is a finding at report level that carries the measurement. A file that is incomplete, or a command that exits other than 0 or prints no number, fails the gate (exit 2). `.gate/` is a protected path.

## Contracts

The six contracts are implemented once, in the core, and work only on graphs, hashes and reports. They are the part of the gate that no existing tool was found to ship.

### C1 Change record

Every change carries one `changes/<id>.yaml` record committed before implementation starts. The implementer may write it. The top-level `gate.yaml` setting `require_human_approval` defaults to `false`. Either `true` or a configured GitHub review policy requires approval.

- **Reason:** exactly one, from a fixed taxonomy (feature, fix, refactor, dependency, performance, compliance), plus the actor who asked for it.
- **Architecture delta:** edges added and edges removed (C2).
- **Acceptance criteria** may be sentences or entries with a unique `id`, a `description` and `verification.type` of `human` or `test`. A test requires a command, and may say `before: pass` when it guards behaviour that works before the change (default `fail`; `c-lean run` requires every check to answer that way before the work). All of these fields participate in the approval digest. Sentence-only records keep their prior digest. The full check and the rules stage run each test once after the record passes C1. A missing command executable, a nonzero exit or a 120-second timeout blocks. Human items are reported for review.
- **Replaced checks:** `replaces` lists test criteria of earlier records as `<change id>/<criterion id>`, each with `because`. `c-lean run` requires every other test criterion of the committed records that passes before the work to pass after it. The entries participate in the approval digest; a record without them keeps its prior digest.
- **Open questions** are sentences that start with `Unclear:`. `c-lean run` does not start while the record has one, unless `--agent-decides` is given.
- **Verified approvals** are optional. If configured, the full check and the rules stage require a clean checkout and live GitHub reviews of the exact PR head. The reviewer policy at the target tip takes precedence over the proposal. The named approver and enough distinct eligible accounts must approve. See the [review policy](../docs/workflow.md#verified-github-approvals).
- **Declared test changes:** existing tests the change will modify or delete, each with a reason (HD03).
- A change that needs two reasons is two changes. The core rejects a record with more than one.
- **Optional approval** allows implementation once the record is committed. Approval metadata does not affect the merge decision.
- **Required approval** needs a non-implementer as the approver and a matching digest of the declared fields. The last commit touching the record must be by a non-implementer.
- **Order** requires the record and any required approval before every implementation commit (C2).

### C2 Architecture delta

The model is `architecture.yaml` in the repo: components, a mapping from code to components, the allowed edges between them, and which components are effect components and boundaries.

- **Closed world:** every production module and type is assigned to the first matching component in model order. Put specific path patterns before catch-all components. An unmapped module or type blocks.
- **Observed delta:** compare the sets of production component edges at head and at the merge base. Resolved local imports count even when no function is called. Multiple dependencies between the same two components in the same direction count once. See the [native contract](native-contract.md) for resolution limits.
- **Check:** observed delta must equal the declared delta. An undeclared edge blocks. A declared edge that the change never adds also blocks, so the model cannot drift ahead of the code.
- **Order:** the commit that changes `architecture.yaml` and the change record precedes every implementation commit in the change.

### Optional project structure

The `structure` stage evaluates [directory rules](../docs/extensions.md#project-structure)
in `architecture.yaml` independently of the dependency delta. Each matching directory
must satisfy every applicable rule. Missing requirements and unexpected files block
by default. The full online check uses the project paths in `HEAD`. Offline and
standalone structure checks use local paths. An absent or empty list adds no checks.

### C3 Trace check

Integration tests run with tracing, and every span carries its component name.

- An observed edge between components that the model does not allow blocks. This catches edges through dependency injection, reflection and messaging that the static graph misses.
- A declared edge that no test exercised is a report, not a failure. In the one industrial study found, 88% scenario coverage coexisted with 34% statement coverage, so this signal mostly measures test coverage.
- Runtime-generated types (proxies, closures, async state machines) are mapped to the component of the type they wrap, or the check produces false violations.

### C4 Test admission

A test is admitted on what it adds, not on its existence.

- **Marginal kill:** a new test with no unique changed-line mutant kill is a candidate for review. It is held against the tests of the base, and then against the other new tests: when another new test makes all of its kills, and those are at least 3, the finding names that test. Of tests with equal kills one is kept. The rows of a parametrised test are judged together as one test. `tests.redundancy` defaults to `report`, which leaves this to the nightly run; `block` makes every check enforce it and `warn` requires acknowledgment. The sample does not prove redundancy.
- **Survivors:** every surviving mutant on changed, covered lines must be killed or waived by a human. There is no score threshold. A mutant that behaves like the code for every input is waived with `c-lean tests waive`. A waiver holds for one replacement on one source line: it follows the line when it moves and ends when the line changes. An entry without `code` covers the whole path.
- **Uncovered lines:** a changed line is a finding when no test reaches one of its mutants (`C4.uncovered`), with one finding per line. `c-lean init` writes `tests.uncovered: block`; a repository without the setting gets a report. `warn` and `off` work too. A waiver works as for a survivor. Full coverage is not asked for: a line without a mutant is not looked at.
- **Survivor messages:** the finding shows what the code becomes and names tests that reach the line, so that an existing test can be strengthened instead of a new one added.
- **Regression proof:** when the change record's reason is `fix`, the head's test files also run on the production code of the base. At least one test that passes on the head must fail there. Such a test is never reported as redundant. Without one, `C4.regression` is reported; `tests.regression` can raise it to `warn` or `block`, or switch it `off`. Tests that cannot load on the old code are no evidence, and the message says so.
- **Ignore list:** mutants in logging, tracing and argument guards are excluded. The list is a protected path.
- **Selection:** the baseline and trace suites always run in full. Graph-based selection requires an explicitly complete call graph and resolved units/test IDs. Bundled adapters do not assert completeness. For deterministic, independent test processes, `tests.isolated_files` can opt into [file-level switch evidence](native-contract.md#test-selection-per-mutant). Insufficient evidence falls back to the full suite.
- **Settled mutants:** by default any kill settles a mutant. Where `tests.redundancy` is `warn` or `block`, a kill by a test of the base does, and so does a kill by new tests that each have a unique kill already. Test files of the change run first. With isolated files the remaining files are then not run for that mutant. The nightly run records every killer.
- **Stored results:** results of the tests and mutants are used again only for the same committed files, base, configuration, gate build and day, and only when every test passed. Findings are always judged again. `--fresh` ignores stored results.
- **Blocked changes:** when a rule that needs no test already blocks the change, the mutants and the traced suite are not run and `C4.deferred` says so. The change stays blocked. `--keep-going` runs them.
- **Pruning:** the nightly run produces the full matrix of which test kills which mutant. A test that kills nothing, or whose kills are a subset of another test's, is listed for human review, never automatic deletion.
- Mutation testing does not catch code that special-cases the tested inputs. Property-based tests are required for components the model marks as core logic.

### C5 Verdict lockfile

The judge is advisory in this version. The contract exists so its verdicts are reproducible when a question is later promoted.

| Question ID | Question |
| --- | --- |
| J01 | Does a name suggested from the body alone match the function's actual name? |
| J02 | Are all statements in the function at one level of abstraction? |
| J03 | Can a meaningfully named function be extracted from this one? |
| J04 | Does this comment restate the code or contradict it? |
| J05 | Does this parameter or field use a primitive where a domain type exists or is warranted? |
| J06 | Does this layer add behaviour beyond forwarding? |

- **Key:** function hash, question ID, rubric version, judge fingerprint (model ID, prompt hash, vote count).
- **Minting:** only in CI, by an odd number of votes (default 5). The vote split is stored. A non-unanimous vote is recorded as pass with a note and never as fail.
- **Prompt:** zero-shot. A rationale is generated only after a fail verdict and is never part of the verdict. In one study, asking for an explanation raised false rejection of correct code from 26% to 73% or more.
- **J01** is asked as suggest-then-compare, which was more stable across runs than direct judging.
- **Storage:** the committed lockfile holds pass verdicts. Fail history is kept outside the repo, so an edit that only changes the hash cannot re-roll a fail.
- **Promotion:** a question becomes blocking only after it is measured on a labelled set from the target codebase. Set size and the acceptable false-rejection rate are open questions.
- **Model retirement:** existing verdicts stay valid. Only new or changed functions are judged by the new model.

### C6 Hardening

- **Protected paths:** `gate.yaml`, `architecture.yaml`, existing `changes/<id>.yaml` files (the implementer may create the current record), baselines, ignore lists, the lockfile, the conformance corpus, CI definitions, linter severity settings, and the agents' own instruction and hook files. The core compares the change's paths against the list and blocks on a match from the implementer identity: the author of a commit or anyone in its `Co-authored-by` trailers.
- **Suppressions:** the only accepted form is HD01. Compiler-level and linter-level disable switches are violations.
- **Conflict:** `c-lean conflict` files a record that the checks and the task cannot both be satisfied, and stops the change for a human. With `--rule` and `--file` it names one finding, and the hooks excuse that finding only. In ImpossibleBench an explicit exit of this kind cut one model's cheating from 54% to 9%.
- **Hooks:** agent hooks refuse an edit of a protected path, check each edit and, in Claude Code, all changed files when the agent finishes. The finish check holds the agent up a bounded number of times. In Claude Code the tests and mutants of each commit also run in the background, on a copy of the commit. They give fast feedback only. CI is the gate, because hooks can fail open.
- **Single-responsibility report:** from the change records, the core counts distinct reasons and actors per component over a trailing window. It is a report only; nothing validates it against defects yet.

## Interchange formats

A native package talks to the core only through the six files below, written to `.gate/out/<language>/`. Existing standards are used where one exists.

| Artefact | Format | Content |
| --- | --- | --- |
| Findings | SARIF 2.1.0 | One result per violation, rule ID from this spec, message in the diagnostic format below |
| Dependency graph | `graph.json` (schema in this spec) | Nodes: symbol ID, kind, component. Edges: from, to, kind (call, construct, inherit, type reference, import) |
| Function units | `units.json` (schema in this spec) | Symbol ID, file, line span, SLOC, normalized hash, statement-sequence hashes |
| Mutation results | Stryker mutation testing report schema | Per mutant: location, status, and which tests cover and kill it |
| Traces | OpenTelemetry spans (OTLP file export) | Attribute `gate.component` on every span |
| Test results | JUnit XML | Test ID and duration |

SCIP input is not implemented. Adapters currently write `graph.json` using the documented schema.

**Symbol IDs** are stable across runs and unique per language: language, package or assembly, fully qualified name, and parameter types.

**Normalized hash.** The hash is what DU01, TS03 and the lockfile key rely on, so its definition is fixed:

1. Take the syntax tree of the function body or statement sequence.
2. Drop comments and whitespace.
3. Replace each identifier with a placeholder numbered by first occurrence.
4. Replace each literal with a placeholder for its type.
5. Keep operators, control structure, call arity and declared types.
6. Serialize the tree in a fixed order and take SHA-256.

Hashes are compared within one language only.

**Diagnostic format.** Every message has three parts, because the reader is usually an agent: the rule ID, what is wrong with the measured value and the limit, and what to do. Example: `SZ01: function Parse has 47 SLOC, limit 30. Split it at a point where the extracted part has a name that is not a restatement of its body.`

## CLI

The CLI is `c-lean`; `install.sh` installs the core and available native packages. [CLI reference](../docs/cli.md) covers scoped help, option validation and exit codes.

| Command | What it does |
| --- | --- |
| `c-lean init` | Detects bundled languages, records installed package versions, writes `gate.yaml`, generates `architecture.yaml` from the current graph for a human to edit, adds the CI job, the protected-path rules and the agent hooks |
| `c-lean check` | Runs every stage on the current change. `--stage <name>` runs one; `check --help` lists all stages |
| `c-lean change new` | Creates a `changes/<id>.yaml` skeleton that the implementer may fill in |
| `c-lean change list` | Prints every change record with where it stands, those that wait for approval first |
| `c-lean change show <id>` | Prints what a record commits the change to |
| `c-lean change approve` | Prints the record and records approval. Refused for the implementer identity |
| `c-lean policy check` | Checks policy declarations without running repository commands |
| `c-lean contracts test` | Runs shared API examples against every implementation |
| `c-lean tests prune` | Prints tests to review from the latest nightly kill matrix |
| `c-lean tests waive <mutant>` | Accepts one mutant that no test can detect or reach. Refused for the implementer identity |
| `c-lean judge mint` | Mints verdicts for unjudged hashes. CI only |
| `c-lean conflict "<text>" [--rule <ID> --file <path>]` | Files a conflict record and exits with code 3 |
| `c-lean explain <rule ID>` | Prints the rule's definition, default and fix guidance |
| `c-lean rules` | Prints every rule with its definition and the limit and severity this repository has set |
| `c-lean rule new <ID>` | Writes `.gate/rules/<ID>.yaml`, a rule of the repository that is complete and switched off |
| `c-lean fitness new <ID>` | Writes `.gate/fitness/<ID>.yaml`, a fitness function of the repository that is complete and switched off |
| `c-lean fitness` | Measures every fitness function of the repository now. Exit 1 when one breaks a fixed limit |
| `c-lean doctor` | Reports installed package versions and specification major-version skew |

**Exit codes**

| Code | Meaning |
| --- | --- |
| 0 | Pass |
| 1 | At least one blocking violation |
| 2 | The gate itself failed or is misconfigured. Treated as a failure, never as a pass |
| 3 | Conflict filed; the change waits for a human |

**Config.** One file for all languages. Thresholds are set once and apply everywhere.

```yaml
spec: 1.0
languages: [csharp, javascript, typescript, python]
implementers: [agent-bot, noreply@anthropic.com]
rules:
  SZ01: { limit: 30 }
  SZ04: { limit: 4 }
  FR03: { limit: 5, severity: warn }
  SZ06: { severity: off }
tests:
  mutation_ignore: .gate/mutation-ignore.yaml
judge:
  mode: advisory
  votes: 5
protected:
  - gate.yaml
  - architecture.yaml
  - .gate/**
  - CLAUDE.md
  - AGENTS.md
  - .claude/settings.json
```

**Installer rules**

- `c-lean init` is idempotent. Existing configuration is retained; generated instruction sections may be refreshed, missing files are written, and missing hooks are added to an existing `.claude/settings.json`.
- It never lowers an existing setting. If the repo already has a stricter linter rule, the stricter one stays.
- It turns on the language's strict modes that the rules depend on (nullable reference types as errors in C#, `strict` in TypeScript, strict type-checker configuration in Python, without running a separate type checker) and reports existing violations as a baseline for a human to accept.
- A baseline is a protected file. Violations in it are reported; new ones block.

## Conformance corpus

A native package cannot be released unless it produces exactly the expected diagnostics, at the severity the policy sets, on every corpus case for its language. The corpus is what stops the per-language implementations from drifting apart.

**Structure of a case**

- A language-neutral description: the rule ID, what the code does, and whether it violates.
- One fixture file per language expressing that same case.
- The expected result per fixture: rule ID and line, or none.

**Minimum per rule**

| Kind | Count | Purpose |
| --- | --- | --- |
| Violating | 3 | The rule fires |
| Conforming | 3 | The rule stays silent, including one case just under the limit |
| Edge | 2 | Exemptions and constructs that differ between languages (lambdas, local functions, generated code, pattern matching) |

**Additional suites**

- **Hash suite:** pairs of fragments that must hash equal (renamed identifiers, changed literals, reformatted) and pairs that must differ (changed operator, changed call arity, reordered statements).
- **Graph suite:** small fixture projects with the expected `graph.json`, covering dependency injection, generics, inheritance and source-level references such as `nameof`.
- **Contract suite:** fixture changes with a `changes/<id>.yaml` and the expected verdict from the core. It is language-neutral and runs against the core only.

**Rules for the corpus**

1. A case is written in the neutral description first. Fixtures follow.
2. If two languages cannot agree on a case, the rule definition is ambiguous. The spec is fixed before any package is.
3. A bug found in a native package becomes a corpus case before it is fixed.
4. The corpus is a protected path, versioned with the spec.

**Versioning.** The spec has a semantic version. Each native package declares the spec version it implements. `c-lean doctor` refuses to run packages on different major versions together.

## Self-hosting

Self-hosting runs the native static checks on the core, harness and packages with warnings blocking, no suppressions and no baseline. Report-level findings remain advisory. The stronger targets below are tracked separately from what CI currently checks.

**What it covers**

- The core, every native package and the corpus harness. Shell installer checks are separate from native static analysis.
- Architecture dependency rules in the native analysis. Full self-hosted C1/C2 history checks are not part of `tools/selfhost`.
- Corpus, CLI and package integration tests. Admitting the gate's own tests under C4 is not implemented.
- One exemption: corpus fixture files, which contain violations on purpose. They live under one protected path and are excluded by path, not by suppression.

**Obvious code.** The gate's code must be readable by someone holding only this spec. These requirements apply to the gate itself, on top of the rule table:

1. **One rule, one file, one entry function.** The file is named after the rule ID. The entry function takes a function unit or a graph and returns findings.
2. **The definition is in the file.** Each rule file opens with the rule ID and its definition sentence copied from this spec. The corpus harness fails if the sentence differs from the spec.
3. **The code reads in the order of the definition.** Measure, compare to the limit, build the message.
4. **No reflection, runtime code generation or dynamic dispatch by name** in rule code or in the core.
5. **No shared mutable state.** A rule is a function of its input. FX01 applies: only the reader and writer components touch the file system.
6. **No framework in the core** beyond a parser, a YAML reader and a hash function. Each dependency is listed in the architecture model with a reason.
7. **Warn-level rules are blocking here.** FX02, FX03, CP01, DC03, FR01, FR02 and FR03 block in the gate's own repositories.

**When a rule does not fit**

If the gate's own code cannot satisfy a rule without contortion, that is evidence against the rule. The rule or its default is changed in the spec, with the case recorded in the corpus. It is never suppressed locally.

**Bootstrap**

1. Version 0 has no gate to run. It is checked by hand against the rule table, and its rule files against the corpus.
2. From the first working native package, each version is built and checked by the previous released version.
3. A release is blocked if the candidate fails when run on itself.

## Build order and open questions

Hardening and test admission come first, because every later layer is void without the first and the second is the problem already hurting CI.

1. **Spec and corpus** for HD, TS, DU01 and SZ rules, in C#, TypeScript and Python.
2. **Hardening (C6):** protected paths, suppression format, `c-lean conflict`, change records (C1).
3. **Test admission (C4):** marginal kill, per-mutant survivors, test selection, nightly pruning.
4. **Hasher and DU01:** the normalized hash, shipped as the clone rule and reused for TS03 and the lockfile.
5. **Architecture delta (C2):** native graph extractors and the equality check.
6. **Remaining deterministic rules:** AR, FX, ER, CP, DC, NM.
7. **Trace check (C3).**
8. **Fragmentation signals:** FR01 to FR04.
9. **Judge (C5):** advisory, with the labelled set built in parallel.

**Open questions**

Each of these needs a decision or a measurement before the related rule can block.

- [ ] What does diff-scoped mutation testing cost on representative projects? Sample timings in the workflow guide are not a general performance guarantee.
- [x] Built-in mutation generators accept changed-line filters; no Stryker.NET dependency is used.
- [ ] What false-rejection rate does each judge question have on real C#, TypeScript and Python functions, and what rate is acceptable for blocking?
- [ ] How large must the labelled set be per question?
- [x] Declared architecture edges are between components. Symbol-level edges are mapped to components by the core.
- [ ] How are message and event edges modelled: messages as components, or sender joined to handler on message type?
- [ ] Are the SZ04 limit of 4 and the FR03 limit of 5 right? Both are guesses.
- [x] Python uses the built-in mutant generator and standalone AST checker; see `native-contract.md`.
- [x] Product: C-Lean; CLI: `c-lean`.

## Sources

The evidence labels in the rule spec and contracts come from the research report "Clean code compiler gate" delivered earlier in this conversation. The studies cited by number in this doc:

- [Chowdhury et al., MSR 2022](https://www.cs.ubc.ca/~rtholmes/papers/msr_2022_chowdhury.pdf): method size and bug-proneness, 785,606 Java methods.
- [Muñoz Barón et al.](https://arxiv.org/abs/2007.12520): cognitive complexity and comprehension.
- [Jiang et al.](https://arxiv.org/pdf/2610.36346): agent extract-to-inline ratios under refactoring pressure.
- [Jin and Chen](https://arxiv.org/html/2603.00539): false rejection of correct code by LLM judges.
- [Nishiura et al., ENASE 2025](https://www.scitepress.org/publishedPapers/2025/133544/pdf/index.html): method-name judging, suggest-then-compare.
- [ImpossibleBench](https://arxiv.org/html/2510.20270v1): agents cheating on tests, and the effect of an explicit exit.
- [Petrović et al.](https://arxiv.org/pdf/2102.11378): mutation testing on changed lines at Google.
- [Meta ACH](https://arxiv.org/html/2501.12862v1): mutant-killing tests that add no coverage.
- [Nicolaescu et al., APSEC 2017](https://swc.rwth-aachen.de/docs/2017_APSEC_Nicolaescu.pdf): ARAMIS runtime conformance and the coverage finding.
- [Stryker.NET configuration](https://stryker-mutator.io/docs/stryker-net/configuration/): `since`, baseline and break thresholds.

### Declared extension guarantees

The optional `policy`, `compatibility`, `contracts`, `effects` and `boundaries` stages
run in the default full check. Their supported models, configuration, commands,
interactions and limitations are specified in [Theory and guarantees](../docs/theory.md).
They cover interval consistency, scalar API variance, shared examples, conservative
effect propagation and exported path boundaries. No arbitrary-program proof is claimed.
