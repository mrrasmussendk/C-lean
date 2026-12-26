# CLI reference

[Overview](../README.md) · [Workflow](workflow.md) · [Extensions](extensions.md)

Start with `c-lean help`. Use `c-lean <command> --help` or `c-lean help <command>`
for scoped help. `c-lean change`, `c-lean rule`, `c-lean tests`, and `c-lean judge`
list their subcommands. Help never executes the requested operation.

## Commands

| Command | Purpose |
| --- | --- |
| `init` | Write missing setup files, [find how the tests run](workflow.md#how-init-finds-your-tests), draft architecture, configure hooks |
| `update` | Install the latest stable [standalone release](installation.md#automatic-updates). Use `--check` to check availability without installing |
| `doctor` | Check installed adapters and spec major versions; note missing hooks and unprotected agent files |
| `check` | Run the complete check or a selected scope |
| `change new <id>` | Create a change record to commit before implementation |
| `change list` | List records, showing pending approvals first when required |
| `change show <id>` | Read a record and its approval status |
| `change approve <id>` | Record a non-implementer’s approval, then commit it. Optional by default |
| `plan <id>` | [Have a coding agent write the record and its checks](workflow.md#have-the-checks-written) from a task, before the work |
| `run <id>` | [Have a coding agent do a change](workflow.md#let-c-lean-run-the-agent) and check the result until it holds |
| `rules` | List built-in rules and repository extensions |
| `explain <ID>` | Read a definition, the instruction the agent is given, and fix guidance |
| `rule new <ID>` | Create a custom rule, initially off |
| `fitness` | Measure enabled fitness functions now |
| `fitness new <ID>` | Create a fitness definition, initially off |
| `policy check` | Validate policy declarations without running repository commands |
| `contracts test` | Run shared API examples against every registered implementation |
| `tests nightly` | Produce the full kill matrix |
| `tests prune` | List tests to review; does not delete tests |
| `tests waive <mutant>` | Accept one surviving mutant that no test can detect; needs `--because` and is refused for implementers |
| `judge mint` | Mint advisory verdicts in CI |
| `conflict <text>` | Write a conflict record and exit 3. `--rule <ID> --file <path>` names the one finding it is about |
| `stats` | Show check costs and recurring findings |
| `instructions` | Refresh generated sections in agent instructions |
| `hook` | Process an agent's hook event from stdin |
| `version` | Print core and specification versions |

The [change workflow](workflow.md#choose-whether-to-require-human-approval) uses the
top-level `require_human_approval` setting in `gate.yaml`. Set it to `true` to require
approval or `false` to opt out. Omitting it is equivalent to `false`. A configured
GitHub review policy still requires approval. Run
`c-lean instructions` to refresh the agent guidance after a change.

## Options

Every command accepts `--root <dir>`, `--help` (`-h`), and `--version`.
Without `--root`, use the current directory. Values can be separated by a space or `=`;
options may precede the command. Quote paths containing spaces.

```sh
c-lean --root "/work/my project" check --base=origin/main
c-lean help fitness new
c-lean conflict -- "--flag-name is required by the external interface"
```

`--` ends option parsing. Unknown options, missing values, repeated options, and
unexpected positional arguments fail with exit 2 before the handler runs.

| Option | Commands | Meaning |
| --- | --- | --- |
| `--base <ref>` | `check`, `judge mint` | Git base ref; default `origin/main` |
| `--offline` | `check`, `judge mint` | Read saved native evidence instead of collecting it |
| `--stage <name>` | `check` | `all` (default), `policy`, `compatibility`, `contracts`, `effects`, `boundaries`, `structure`, `rules`, `fitness`, `delta`, `tests`, `trace`, `judge` |
| `--file <path>` | `check` | Fast native-rule feedback for one file |
| `--fresh` | `check` | Run the tests even when [the same code was tested before](workflow.md#results-that-are-used-again) |
| `--ahead` | `hook` | Run the tests and mutants of the last commit [in the background](workflow.md#agent-hooks) |
| `--keep-going` | `check` | Run the mutants even when the change is [blocked already](workflow.md#what-the-mutation-run-costs) |
| `--json` | `check` | Print one JSON object instead of text |
| `--agent <name>` | `plan`, `run` | `claude`, `codex` or `opencode`. Required |
| `--task <path>` | `plan`, `run` | A text file with the task in full. Required for `plan` |
| `--model <name>` | `plan`, `run` | The model, in the agent's own notation |
| `--rounds <number>`, `--minutes <number>` | `plan`, `run` | How often the agent may be sent to work (default 4), and how long one round may take (default 60) |
| `--budget <dollars>` | `plan`, `run` | Start no round after this much is spent. Not for `codex`, which does not report cost |
| `--full-access` | `plan`, `run` | Let the agent run any command without asking |
| `--fresh` | `run` | Forget an earlier run and record the state before the work again |
| `--agent-decides` | `run` | Start although the record still has points that start with `Unclear:` |
| `--rule <ID>`, `--file <path>` | `conflict` | The rule that cannot be satisfied, and where |

`--file` cannot be combined with `--base`, `--offline`, or `--stage`. It does not
run repository extensions or contracts. Use the full check for a merge decision.

`--json` works with every other `check` option. It prints one object with the exit code,
every finding, its fix guidance and its fingerprint; the
[schema](../spec/schemas/check-result.schema.json) describes it. When the gate itself fails
(exit 2) the object has the reason in `error`. An unknown option is rejected before that,
with text on standard error only. Progress lines go to standard error.

## Understand the stages

```mermaid
flowchart TD
    Collect[Collect shared native evidence] --> Rules[rules: native findings, custom rules and change policy]
    Collect --> Fitness[fitness: repository measurements]
    Collect --> Delta[delta: architecture change]
    Collect --> Tests[tests: admission]
    Collect --> Theory[policy, compatibility, contracts, effects, boundaries]
    Theory --> Decide
    Paths[Project paths] --> Structure[structure: required and permitted files] --> Decide
    Collect --> Trace[trace: observed component edges]
    Collect --> Judge[judge: advisory verdicts]
    Rules --> Decide[Hardening and exit code]
    Fitness --> Decide
    Delta --> Decide
    Tests --> Decide
    Trace --> Decide
    Judge --> Decide
```

`c-lean check --stage structure` checks [layout rules](extensions.md#project-structure)
against local files without running analyzers or tests. A full online check evaluates
the layout of `HEAD`. A full offline check uses the local tree for this stage.

Other online stages still collect shared native evidence, which may run tests and mutation work. A stage
passing says nothing about stages you omitted. Keep `c-lean check` without `--stage`
in CI.

Offline checks still run acceptance commands from valid records, command rules, fitness commands
and shared contract examples for their selected stages. With [verified GitHub approvals](workflow.md#verified-github-approvals)
enabled, the full check and the rules stage require a live review lookup and reject `--offline`.
API compatibility requires `.gate/base/api.json` when the head declares an API.
See [evidence-backed checks](theory.md) for each new stage and its limits.
They cannot judge fitness ratchets without a base checkout. `c-lean fitness` likewise
measures fixed limits only. Both report the measured value; use an online fitness
stage to compare base and head.

## Read a result

| Severity | Meaning |
| --- | --- |
| `block` | Must be resolved unless explicitly baselined by policy |
| `warn` | Blocks until acknowledged by a human |
| `report` | Recorded; does not block |
| `off` | Not evaluated as an enabled repository extension; native findings are not enforced |

| Exit | Next action |
| --- | --- |
| 0 | This requested scope passed |
| 1 | Resolve blocking or unacknowledged warning findings |
| 2 | Repair the named command, argument, input file, or tool installation |
| 3 | Have a human review the filed conflict |

Fitness fingerprints use the full finite numeric value. An old acknowledgement of a
rounded value does not excuse a different precise measurement; review and acknowledge
the actual value again. Standalone `fitness` does not apply the check's acknowledgement
or baseline files; its exit reflects the raw enabled fixed-limit findings.
