# Architecture and extension boundaries

```mermaid
flowchart TB
    CLI[CLI: commands and validation] --> Collect[Collectors: config, Git and adapters]
    CLI --> Evaluate[Rules and contracts]
    Collect --> Effects[Effects: processes and files]
    Collect --> Parse[Parsers]
    Parse --> Model[Immutable evidence model]
    Collect --> Model
    Evaluate --> Model
    Catalog[Command catalogue] --> CLI
    YAML[YAML extensions] --> Collect
    Native[Native adapter executables] --> Effects
```

[Overview](../README.md) · [Extension contracts](extensions.md) · [Rule interactions](../spec/rule-interactions.md)

C-Lean is open to new repository checks and language adapters through explicit
contracts. Changing policy or the interchange protocol is a deliberate core change.
The open/closed principle does not mean that no source file can ever change.

## What stays stable

| Boundary | Extension mechanism | Verification |
| --- | --- | --- |
| Repository rules | Pattern or external command in `.gate/rules` | Validate YAML and command output; judge changed lines |
| Fitness functions | External command in `.gate/fitness` | Finite measurement, limits, timeout and optional base comparison |
| Published API | `.gate/api.json` scalar input/output contracts | Variance checks against the base; strict manifest validation |
| Implementations | `.gate/contracts.yaml` commands | The same declared examples run against every implementation |
| Component boundaries | `pure` and `exports` declarations | Transitive effect/unknown propagation and exported path checks |
| Language adapters | `packages.<id>.command` and optional `extensions` | Native protocol, output schemas and conformance corpus |
| CLI operations | Typed `CommandEntry` registration | Dispatch, help, usage and option validation share metadata |
| Stage evaluation | `Stages.Named` registration | Each evaluator consumes `CheckInput` and returns findings |
| Effect access | Explicit process/file adapters | FX01 and architecture dependency checks |

Adding a command requires a handler and registration in `CommandCatalogue`; the
routing algorithm and help renderer do not need another conditional. A new stage
still needs any new evidence wired into collection. This is a composition boundary,
not an automatic discovery claim.

No dependency-injection framework or reflection is needed. A single-implementation
interface is not added simply to satisfy an abstract extensibility goal: FR01 permits
it at a declared boundary when there is a concrete boundary to model. Records,
functions, executable protocols, and explicit registrations do most of the work.

## Policy is separate from execution

```mermaid
sequenceDiagram
    participant CLI
    participant Collector
    participant Plugin as Repository command
    participant Rules as Pure evaluator
    participant Policy as Hardening
    CLI->>Collector: Selected stage and repository
    Collector->>Plugin: Documented input and environment
    Plugin-->>Collector: Findings or finite measurement
    Collector-->>CLI: Validated evidence
    CLI->>Rules: CheckInput
    Rules-->>CLI: Findings and fingerprints
    CLI->>Policy: Findings, baseline, acknowledgements
    Policy-->>CLI: Ordered findings and exit code
```

Repository command rules execute only for `rules` or `all`; fitness commands only for
`fitness` or `all`; shared behavior commands only for `contracts` or `all`.
`policy check` only reads declarations. A command cannot silently substitute malformed
output for a pass.
The pure evaluators do not start processes or read source files themselves.

## How to change a built-in policy

1. Update its definition and defaults in `spec/rules.yaml` and the specification table.
2. Record the interaction with existing rules, especially when fix guidance touches another rule.
3. Add a language-neutral case. Use the case's `rules` list to check interacting rules together.
4. Implement it in the owning core/native rule and keep the rule-file header aligned.
5. Run the conformance suites, consistency check, integration checks, and self-hosting.

The corpus is finite evidence, not a proof over all possible programs. A new custom
rule or changed threshold can introduce an incompatible policy; make the conflict
visible rather than silently choosing one rule over another.
