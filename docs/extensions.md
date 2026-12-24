# Extend C-Lean

```mermaid
flowchart LR
    YAML[Repository YAML] --> Load[Validate and load]
    Tool[External command] --> Evidence[Collect evidence]
    Load --> Evidence
    Evidence --> Rule[Pure rule evaluation]
    Rule --> Decision[Severity and acknowledgements]
    Decision --> CLI[Report and exit code]
```

[Back to the overview](../README.md) · [Native adapter protocol](../spec/native-contract.md)

Choose the smallest extension point that answers the question. Repository extensions
are configuration and executables; adding one does not require rebuilding C-Lean.

| Need | Add | Core changes? |
| --- | --- | --- |
| Detect a line pattern | `.gate/rules/<ID>.yaml` with `pattern` | No |
| Analyze changed lines with your own tool | `.gate/rules/<ID>.yaml` with `command` | No |
| Measure the whole repository | `.gate/fitness/<ID>.yaml` and a command | No |
| Preserve published input/output promises | `.gate/api.json` | No |
| Test interchangeable implementations | Commands in `.gate/contracts.yaml` and shared API examples | No |
| Hide component internals or declare purity | `exports` or `pure` in `architecture.yaml` | No |
| Require a layout or restrict file names | [`structure` in `architecture.yaml`](#project-structure) | No |
| Support another language | Native adapter plus `packages` configuration | No |
| Add a built-in CLI operation | A handler and one `CommandCatalogue` entry | Registration only; dispatcher and help stay unchanged |
| Change what a built-in rule means | Specification, implementation and corpus | Yes: this changes policy, rather than adding a plugin |

The extension boundary is the documented process/file protocol. The core does not
load plugin assemblies or dispatch through reflection. New commands use a typed
handler in the catalogue; new stages are registered in `Stages.Named`.

## Project structure

Add `structure` alongside `components` and `edges` in `architecture.yaml`. Omit it
or use `structure: []` to disable layout checks. No change to `gate.yaml` is needed.

```yaml
structure:
  - path: .
    required: [README.md, "src/features/*/"]

  - path: src/features/*
    required: [domain/, application/, infrastructure/, index.ts]
    additional_files: false

  - path: src/features/*/domain
    allowed: ["*.entity.ts", "*.value-object.ts", "*.repository.ts"]
    severity: report
```

The first rule requires a README and at least one feature. The second requires
the same layout in each feature and blocks extra files such as
`src/features/billing/helpers.ts`. The third reports unexpected names inside
each domain directory. For example, `billing/domain/order.entity.ts` passes
and `billing/domain/order.ts` produces a report.

| Field | Meaning |
| --- | --- |
| `path` | Required directory path or glob relative to the repository. Use `.` for the root. |
| `required` | Each listed pattern must match at least one file relative to the selected directory. Other files are allowed by default. |
| `allowed` | Restrict files to these optional patterns plus the required patterns. An empty list permits only required entries. |
| `additional_files` | Set to `false` to permit only required and allowed patterns. Explicit `true` conflicts with an `allowed` list. |
| `severity` | Defaults to `block`. Use `report` for a trial run, `warn` to allow acknowledgement, or `off` to pause one rule. |

Use forward slashes and quote patterns starting with `*`. A single `*` stays in
one path segment. A double `**` crosses directories. A trailing slash such as
`domain/` includes everything below that directory. A required directory must
contain an included file because Git does not track empty directories. Symlinks
count as individual entries and the check never follows them.

Every matching rule applies. A literal target keeps its requirements if deleted.
A wildcard target checks each existing match and passes if there are none.
Use a parent requirement like `"src/features/*/"` above to prevent deletion of
the last match. Files excluded by `paths.excluded` or `.c-leanignore` cannot
satisfy requirements or trigger unexpected-file findings. The gate skips its
own `.gate/` directory and Git metadata.

Run `c-lean policy check` to validate the configuration. Run
`c-lean check --stage structure` to check the working tree immediately without
adapters, saved snapshots or a test run. This preview and full offline checks
include local files, even untracked ones. Exclude generated directories as needed.
The full online gate uses files committed in `HEAD`. Missing requirements
produce `STRUCTURE.missing` and disallowed files produce `STRUCTURE.unexpected`.
The [finish hook](workflow.md#agent-hooks) checks the layout too, for the files git tracks or would add.
Run `c-lean instructions` to refresh the layout guidance for coding agents.

## Add a language adapter

The adapter implements the [native contract](../spec/native-contract.md): `--version`,
`analyze`, and, for full mutation/trace checks, `mutants` and `instrument`.
Configure the project's own test command as well.

```yaml
languages: [python, example]
packages:
  example:
    command: tools/gate-example
    extensions: [.example]
tests:
  commands:
    example: tools/test-example
```

Merge this into the `gate.yaml` created by `c-lean init`; keep its `spec`,
`implementers`, `protected`, and other settings. `example` is a placeholder for your
adapter, not a bundled analyzer. Use a lowercase language ID. The command is an
executable path or a name on PATH, not a shell command with arguments. Extensions
select the adapter for `check --file`; every suffix has one enabled-language owner.
A package may omit extensions if it only participates in full checks.

`init` auto-detects the four bundled languages. For another language, supply its
configuration first. The core reads the adapter's standard outputs under its
language ID. Compatibility with the protocol still needs conformance testing; merely
registering a command does not prove that the adapter implements the rules.

Two points are easy to miss:

- **Severity.** Write each finding's `level` from `rules.<ID>.severity` in `gate.yaml`, or
  the spec's default. The gate trusts it: a blocking finding written as `note` does not
  stop a merge. The conformance runner compares severities, so run it on your adapter.
- **Edited files.** Checks from hooks and `check --file` set `GATE_EDITED_FILES`. An adapter
  may use it to [do less work](../spec/native-contract.md#edited-files), or ignore it.

## Command contracts at a glance

| Extension | Input | Standard output | Success exits | Stage |
| --- | --- | --- | --- | --- |
| Pattern rule | Matching changed files | Findings generated by the core | — | `rules` |
| Command rule | File paths on stdin, one per line; `GATE_RULE` | `path:line: message` per violation | 0 or 1 | `rules` |
| Fitness command | Repository cwd; `GATE_FITNESS` | Finite number on last nonblank line | 0 | `fitness` |

Rule and fitness commands run as a program and space-separated arguments, without a
shell. Put pipes, environment expansion, or arguments requiring quoting in a wrapper
script. Keep diagnostic logs on stderr for command rules. Fitness commands may print
build progress before the final number. A new YAML file starts **off**: edit and review
it, enable it, then use `rules`, `explain <ID>`, and the appropriate stage to inspect it.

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
- `c-lean fitness` measures every enabled function now and exits 1 for a broken block- or warn-level fixed limit. Report-level findings do not block.
  `c-lean rules` lists them, `c-lean explain <ID>` explains one, and the section in
  `CLAUDE.md` and `AGENTS.md` tells the agent about them.
- A warn-level finding is acknowledged in `.gate/acks.yaml` like any other; the
  acknowledgement names the full-precision measured value, so a different value needs a new one. `max`, `min`, and `timeout_seconds`, when present, must be finite scalar numbers.
- The ID follows the rule for rule IDs, and cannot be the ID of a rule.
- `.gate/` is a protected path, so a human sets the limits, and the implementer cannot.

## Opting out of a rule

The `rules` keys in `gate.yaml` must identify built-in rules or repository rules
registered under `.gate/rules/`. An unknown ID or a contract ID such as `C4.failing`
is a configuration error (exit 2). To switch off a rule, set its severity to `off`.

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

## Declare what extensions must preserve

See [theory and guarantees](theory.md) for `.gate/api.json` compatibility domains,
`.gate/contracts.yaml` shared examples, component `pure`/`exports` declarations, and
shared fitness `metric` identities. Each is opt-in data interpreted by a stage; adding
an implementation changes configuration and its executable, not the core dispatcher.
Graph completeness assertions are optional and default to unknown. Only adapters that
can justify them may enable purity certification or selective mutation test runs.
