# C-Lean

```mermaid
flowchart LR
    Change[Code change] --> Native[Language analyzers]
    Native --> Data[Findings, graph and test data]
    Plugins[Repository rules and fitness commands] --> Core
    Policy[Configuration and change record] --> Core
    Data --> Core[C-Lean core]
    Core --> Result{Decision}
    Result -->|0| Pass[May merge]
    Result -->|1| Block[Resolve findings]
    Result -->|2| Error[Repair configuration or tooling]
    Result -->|3| Human[Human reviews conflict]
```

A merge gate for changes written by coding agents. C-Lean checks code quality,
architecture, tests, and repository-specific limits, then explains what blocks a merge.

**Start here:** [Install](docs/installation.md) · [CLI reference](docs/cli.md) ·
[Change workflow](docs/workflow.md) · [Extensions](docs/extensions.md) ·
[Rule interactions](spec/rule-interactions.md) · [Theory and guarantees](docs/theory.md)

## How it works

C#, JavaScript, TypeScript, and Python adapters are bundled. Other adapters can join through the
[native protocol](spec/native-contract.md), with configuration rather than core edits.
Rules and contracts evaluate collected evidence; effects stay in the collectors and
process/file adapters.

## Does it catch real bugs?

Yes, some that green tests and full coverage let through. We took 122 Python functions with a bug written by a person, and kept only the
tests that do not notice it.

| Measured on the current source | Result |
| --- | --- |
| Bugs stopped although the tests covered **every line and branch** | **31 of 68** (46%) |
| All of the bugs stopped, whatever the coverage | **82 of 122** (67%) |
| Bug found by the tests C-Lean asked for, where it could ask for one | **43 of 46** (93%), against 56% for as many random tests |
| Correct code with its full tests that is stopped too | 35 of 122 (29%); at least 10 had a real gap in the tests |
| Wait after an edit, median | 0.5 s on Flask (7,000 lines), 0.9 s on Rich (23,000), 4 s on Django (134,000) |

These count the test check only, not the style rules. For Python, the opt-in `tests.mutants: thorough` stops 116 of the 122 bugs (95%) with every
rule on, but also 74 of the 122 correct solutions (61%). On [99 bugs it was not tuned on](bench/bugs/README.md#bugs-it-was-not-tuned-on), its test check alone stops 92 (93%), and 77 of the correct programs (78%). [Method, all results and limits](bench/bugs/README.md): it needs no
model or API key, so you can run it yourself.

## Get started

Two commands, the second one in your project:

```sh
curl -fsSL https://raw.githubusercontent.com/mrrasmussendk/C-lean/main/install.sh | sh
c-lean init
```

`init` finds your languages and [how your tests run](docs/workflow.md#how-init-finds-your-tests), drafts the architecture,
and adds the CI job and the agent hooks. Read through what it wrote, commit it, and start your first change:

```sh
c-lean change new add-invoices
```

`c-lean help` shows at any time what is left to set up, and the next step.

The CLI is a standalone native program: **Python projects need no .NET or Node**.
Python 3.13+ is needed for Python, Node 22+ for JavaScript and TypeScript, and .NET 10 only for C#
or building the core from source. The installer adds an adapter for each of these it finds; choose
them yourself with `GATE_LANGUAGES=python sh` in place of `sh`. See
[installation options](docs/installation.md) for local archives, PATH setup and GitHub Actions.

For [JavaScript projects](docs/installation.md#javascript), select `GATE_LANGUAGES=javascript`.
The gate detects `.js`, `.jsx`, `.mjs` and `.cjs` files without a TypeScript configuration.

Standalone installs tracking `latest` [update automatically](docs/installation.md#automatic-updates).
Run `c-lean update --check` to see what’s available or `c-lean update` to upgrade now.
Set `GATE_AUTO_UPDATE=0` to disable background checks.

## Check extension promises

```sh
c-lean policy check          # detect contradictory declarations; no commands run
c-lean contracts test        # run shared examples against registered implementations
c-lean check                # all stages, including declared API and boundary checks
```

Optional API manifests, exported component paths and purity declarations make the
intended extension points explicit. Unknown effect evidence stays unknown; incomplete
call graphs run the full test suite. [Configure these checks](docs/theory.md).

## Enforce a project layout

Add an optional `structure` list to your existing `architecture.yaml`. For example,
require a public entry point and a domain directory in every feature.

```yaml
structure:
  - path: src/features/*
    required: [index.ts, domain/]
```

Run `c-lean check --stage structure` for local feedback. The full merge check
enforces these rules automatically. Add `severity: report` to preview a rule
without blocking merges. See [directory rules and file naming](docs/extensions.md#project-structure).

## The daily loop

```mermaid
flowchart LR
    Record[Commit change record] --> Required{Human approval required?}
    Required -->|No, default| Implement[Implement the change]
    Required -->|Yes| Approve[Human approves and commits]
    Approve --> Implement
    Implement --> Fast[Check edited files]
    Fast --> Implement
    Implement --> Full[Full check in CI]
    Full --> Review[Review findings and acceptance criteria]
```

```sh
c-lean change new add-invoices          # fill in and commit the record before coding
c-lean change show add-invoices         # review scope and approval status
c-lean check --file src/invoices.py     # fast feedback while editing
c-lean check --base origin/main         # complete merge decision
```

**Human approval is optional by default**, including for existing repositories without
the setting. Set `require_human_approval: true` in `gate.yaml` to require a non-implementer
to run `c-lean change approve <id>` and commit the approval before implementation.
Set it to `false` to opt out of local approval. A configured GitHub review policy
still requires approval. Run `c-lean instructions` after switching modes.
See the [workflow](docs/workflow.md) for protected paths, test commands and hooks.

**Working with a coding agent, start with the hooks.** `c-lean init` installs
[agent hooks](docs/workflow.md#agent-hooks). Claude Code and OpenCode are refused edits of
protected files, get findings after each edit, and are sent back while findings are left when
they finish. In OpenCode that last check needs the terminal app or the server of OpenCode 1.
Hooks are feedback, and CI remains the gate.

`c-lean plan` and `c-lean run` are an [option on top](docs/workflow.md#let-c-lean-run-the-agent),
for when you want to approve the checks before the work or protect what earlier changes did.
In our benchmark they took 2.2 to 2.5 times the tokens of plain instructions, without passing
clearly more hidden tests. Already using C-Lean?
[Update your repository](docs/installation.md#update-a-repository-to-050).

The [change record](docs/workflow.md#executable-acceptance-criteria) can pair each
requirement with a test command or a review by a person. The architecture check
compares promised and actual dependency changes, including resolved local imports
in Python, JavaScript, TypeScript and C#. Teams can also [require GitHub reviews](docs/workflow.md#verified-github-approvals)
of the exact pull request commit before the full gate runs.

## Choose the right check

| Question | Command | Scope |
| --- | --- | --- |
| What can I run? | `c-lean help` | Commands and setup checklist |
| How does this command work? | `c-lean check --help` | Usage, options and defaults |
| What would prove this task is done? | [`c-lean plan <id> --task <path> --agent <name>`](docs/workflow.md#have-the-checks-written) | An agent writes the record and its checks; c-lean refuses checks that prove nothing |
| Can an agent do this change, with proof? | [`c-lean run <id> --agent <name>`](docs/workflow.md#let-c-lean-run-the-agent) | Works in rounds until the acceptance checks pass |
| What is wrong with this edited file? | `c-lean check --file <path>` | Native rules for one file |
| Can this change merge? | `c-lean check --base origin/main` | All stages and hardening |
| How does a script read the result? | `c-lean check --json` | One JSON object with findings and fixes |
| Which rule applies? | `c-lean rules`, `c-lean explain <ID>` | Current policy and guidance |
| What are my metrics now? | `c-lean fitness` | Enabled fitness functions; fixed limits |
| Why did one stage fail? | `c-lean check --stage fitness` | Selected stage; ratchets use the base |
| Can tooling run? | `c-lean doctor` | Installed adapter versions |

Selected stages are diagnostic checks, **not a substitute for the full CI check**.
Online collection may still run native analysis and tests to build shared evidence.
Repository command rules run only for `rules`/`all`; fitness commands only for
`fitness`/`all`. `--offline` uses saved native evidence, still runs selected repository
extensions, and has no base checkout for fitness ratchets.

## Extend without changing the engine

| Your requirement | Extension |
| --- | --- |
| Ban a source pattern | `c-lean rule new NO-TODO` |
| Run a custom changed-line analyzer | A command rule in `.gate/rules/` |
| Limit bundle size, build time, or dependency count | `c-lean fitness new BUNDLE-SIZE` |
| Add a language | A native adapter configured in `gate.yaml` |

Extensions start off and are enabled by the policy owner. Their input/output contracts,
examples, and configuration are in the [extension guide](docs/extensions.md).
The [architecture guide](docs/architecture.md) identifies stable boundaries and the
places where registration or policy changes are intentional.

## Rules that work together

Small functions, low duplication, and limited indirection constrain the same design
from different directions. An exemption is explicit: for example, FR02 allows the
thin effect wrappers needed by FX01. Anonymous forwarding callbacks are also exempt
in all bundled adapters.

The [interaction review](spec/rule-interactions.md) covers every built-in rule, explains
likely tensions, and links to joint conformance cases. Configurations and arbitrary
custom commands can still impose incompatible requirements; the gate cannot prove
their satisfiability. File a conflict when the task and policy cannot both be met.

## Build and verify

```sh
dotnet build core -c Release
(cd packages/typescript && npm ci && npm run build)  # Builds JavaScript and TypeScript.
# Use Python 3.13+ with PyYAML installed for the harness and Python adapter.
PYTHONPATH=harness python3 -m unittest discover -s harness/checks -p 'check_*.py'
harness/bin/gate-corpus core
python3 -m unittest discover -s core/checks -p 'check_*.py'
python3 tools/check_rule_consistency.py
harness/bin/gate-corpus python
harness/bin/gate-corpus javascript
python3 packages/javascript/checks/check_javascript.py
harness/bin/gate-corpus typescript
harness/bin/gate-corpus csharp
tools/selfhost
```

CI runs the core and the four language suites in parallel. The `conformance`
check requires all five to pass. Each native suite runs two isolated analyzers
at a time and reports results in fixture order. Local runs default to one.
Use `GATE_CORPUS_JOBS=2 harness/bin/gate-corpus typescript` to match CI.
The native harness accepts 1–8 workers.

| Path | Responsibility |
| --- | --- |
| `spec/` | Policy, native protocol, schemas and rule-interaction decisions |
| `core/` | Collectors, shared rules/contracts and CLI |
| `packages/<language>/` | Native analysis, mutants and instrumentation |
| `corpus/` | Neutral cases, language fixtures and core contract fixtures |
| `harness/` | Conformance runner |
| `core/checks/` | CLI and extension integration checks |
| `tools/selfhost` | Check the gate with its own analyzers |

## Current limits

The bundled adapters run as commands; Roslyn `DiagnosticAnalyzer` hosting, an ESLint
plugin, and SCIP input are not implemented. Self-hosting runs static rules without
suppressions or baselines; the gate's own tests are not admitted through C4's kill
matrix. The judge remains advisory. `tools/judge` and the OpenCode hook have local
stub/event tests, not verification against their live services.

[Specification](spec/spec.md) · [Implementation decisions](spec/amendments.md)
