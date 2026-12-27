# Evidence-backed checks and their limits

```mermaid
flowchart TD
    Change[Proposed change] --> Policy[Check policy consistency]
    Policy --> API[Preserve declared API promises]
    API --> Examples[Run shared implementation examples]
    Examples --> Architecture[Check effects and exported interfaces]
    Architecture --> Evidence{Complete dependency evidence?}
    Evidence -->|Yes| Selected[Run reaching tests]
    Evidence -->|No| Full[Run the full test suite]
    Selected --> Review[Evaluate findings and mutation evidence]
    Full --> Review
    Review --> Result[Report the decision and its limits]
```

C-Lean uses several established ideas to make extensions safer. The guarantees below
apply to the declared model and supplied evidence. Passing examples or static checks
is not a proof of arbitrary program behavior.

| Idea | What C-Lean checks | Try it |
| --- | --- | --- |
| Constraint consistency | Intersections of enforced numeric intervals; incompatible purity declarations | `c-lean policy check` |
| Behavioral subtyping | Accepted inputs may widen; promised outputs may narrow | `c-lean check --stage compatibility` |
| Shared contract testing | Every implementation receives the same examples | `c-lean contracts test` |
| Abstract interpretation | Known effects and uncertainty propagate through calls to a fixed point | `c-lean check --stage effects` |
| Information hiding | Cross-component dependencies target explicitly exported files | `c-lean check --stage boundaries` |
| Conservative regression selection | Incomplete evidence selects the full suite | Inspect `.gate/out/<language>/selection.json` |
| Metamorphic testing | Generated transformations preserve expected relationships | `dotnet run --project core/checks/Properties.Tests -c Release` |

All five new stages—`policy`, `compatibility`, `contracts`, `effects`, `boundaries`—also
run in the default full check. `policy check` and `contracts test` work without saved
native snapshots. No new language-specific branches are needed in the core.

## Find impossible policies before changing code

```mermaid
flowchart LR
    Fixed[Fixed min and max] --> Intersection[Intersect bounds by metric]
    Base[Successful base measurement] --> Ratchet[Ratchet adds a bound]
    Ratchet --> Intersection
    Intersection --> Decision{Lower bound exceeds upper?}
    Decision -->|Yes| Conflict[Report both conflicting constraints]
    Decision -->|No| Feasible[An allowed numeric value exists]
```

For one metric, C-Lean intersects all enforced lower and upper bounds. An intersection
is empty exactly when the greatest lower bound exceeds the least upper bound.
Numeric bounds use finite IEEE 754 binary64 values; arbitrary-precision decimal
constraints are not represented. The
finding names the two conflicting constraints. Equality is allowed.

Separate fitness functions can declare the same `metric` identity:

```yaml
# .gate/fitness/SIZE-FLOOR.yaml
id: SIZE-FLOOR
definition: Keep the agreed minimum capacity
severity: block
command: tools/measure-capacity
metric: capacity-items
min: 20
```

A second enforced function with `metric: capacity-items` and `max: 10` conflicts.
Only reuse a metric identity for the same quantity and scale. Without `metric`, the
function ID is its identity. `report` and `off` bounds do not impose an obligation,
so they do not make an enforced policy contradictory. `warn` bounds do impose an
obligation until acknowledged and participate in declaration checks.

`c-lean policy check` reads declarations and never runs repository commands. It checks
fixed bounds and reports that ratchet consistency remains unknown without a base.
Full online checks also include successful base measurements: for example, `min: 20`
and `ratchet: down` with a base value of 10 are impossible together. Selected
`fitness` checks detect conflicts among the functions they actually measure.

File filters can activate multiple policies in one change; declaration checks consider
that possibility. Custom rule executables, arbitrary relationships between different
metrics, path-glob satisfiability, and the truth of a measurement are outside this model.
A feasible interval does not establish that the implementation can attain a value in it.

This is the interval fragment of constraint solving. An SMT solver would be appropriate
for richer logical formulas; adding one is unnecessary for interval intersection.
[Z3's guide](https://microsoft.github.io/z3guide/docs/logic/propositional-logic/) explains
satisfiability and conflicting constraint subsets.

## Keep published contracts compatible

```mermaid
flowchart LR
    OldInputs[Previously accepted inputs] -->|Must remain accepted| NewInputs[New input domain]
    NewOutputs[New promised outputs] -->|Must satisfy| OldOutputs[Previous output promise]
```

Declare an optional `.gate/api.json` manifest. Stable operation IDs describe positional
and named scalar parameters and a scalar result. Supported domains are `number`,
`string`, and `boolean`; nullability and requiredness are explicit. Numbers can have
inclusive finite `min`/`max` bounds; strings can have a nonempty `values` list.

```json
{
  "operations": [{
    "id": "double",
    "parameters": [{
      "name": "x", "required": true,
      "domain": {"type": "number", "nullable": false, "min": 0, "max": 100}
    }],
    "result": {"type": "number", "nullable": false, "min": 0, "max": 200},
    "examples": [{"arguments": [2], "result": 4}]
  }]
}
```

| Change | Result |
| --- | --- |
| Add an operation or append optional parameters | Compatible |
| Accept more inputs or promise a narrower result domain | Compatible |
| Remove/rename/reorder an existing parameter or operation | Breaking |
| Require a previously optional or newly added parameter | Breaking |
| Narrow accepted inputs, widen possible outputs, or change domain type | Breaking |

A different operation ID is a separate API version. The old ID must remain while old
callers depend on it. Unknown fields, duplicate IDs, malformed bounds, unsupported
types, and empty domains fail validation rather than silently weaken a promise.
See the [manifest schema](../spec/schemas/api.schema.json).

Online checks read the base manifest from the merge-base checkout. Offline checks use
`.gate/base/api.json`. When a head manifest exists, that offline baseline is required;
use `{"operations":[]}` only for an explicitly empty initial API. Removing the head
manifest still detects removal of operations present in the base.

The compatibility result concerns these declarations. It does not infer a public API
from source, check default-argument behavior, or prove exceptions, termination, state
invariants, history constraints, binary/ABI compatibility, or implementation correctness.
The broader foundation is [Liskov and Wing's behavioral subtyping paper](https://www.cs.cmu.edu/~wing/publications/LiskovWing94.pdf).

## Run the same examples against every implementation

Register implementations in `.gate/contracts.yaml`:

```yaml
implementations:
  memory: tools/contract-memory
  database: tools/contract-database
timeout_seconds: 30
```

Run `c-lean contracts test`. Each example starts each command in the repository root,
writes one JSON request to stdin, and expects exactly one JSON result on stdout:

```text
stdin:  {"operation":"double","arguments":[2]}
stdout: 4
```

Commands use the same executable-and-space-separated-arguments convention as fitness
commands; put shell logic in an executable script. Log to stderr. Every implementation
must exit zero and match the expected JSON value. A mismatch, invalid JSON, nonzero
exit, or timeout fails. Every operation needs at least one example, and the examples'
inputs and outputs must satisfy its declared domains before any command runs.

These are shared examples, not exhaustive verification. Add boundary cases and domain
properties alongside them. The full check runs this suite when its manifest exists;
`--stage contracts` runs it alone. Offline mode still executes these commands. Choose
implementations configured for disposable test data, as with your ordinary test suite.

## Keep pure code pure, including through helpers

```yaml
# architecture.yaml
components:
  - name: pricing
    paths: ["src/pricing/**"]
    pure: true
  - name: storage
    paths: ["src/storage/**"]
    effect: true
```

`pure: true` opts into a stricter promise than the existing FX01 rule. FX01 restricts
where direct effect APIs occur; it does not prevent an orchestrator from calling an
effect wrapper. Pure components must have neither direct nor transitively reachable
effects. Declaring both `pure: true` and `effect: true` is rejected as contradictory.

The analysis propagates known effects and unresolved evidence backwards through `call`
and `construct` edges until nothing changes, including in cycles. Findings show a
witness such as `calculate -> load -> readFile`. A pure function with incomplete evidence
gets `EFFECT.unknown`; it never becomes pure merely because no effect was observed.

Adapters may supply `effectsComplete: true` on a function only when all its direct
effects and possible call targets are resolved. Omitted metadata is false. Dangling
call targets, duplicate IDs and unresolved construction targets remain unknown.
The bundled adapters explicitly leave this evidence incomplete: their syntax/semantic
heuristics do not certify every external effect, callback, or dynamic dispatch target.
They can report known effect paths, but cannot currently certify pure components.

This finite may-analysis follows the approach of
[Cousot and Cousot's abstract interpretation](https://cs.nyu.edu/~pcousot/publications.www/CousotCousot-POPL-77-ACM-p238--252-1977.pdf).
Language-level systems such as [Koka](https://arxiv.org/abs/1406.2061) provide stronger
effect guarantees in their own language model; C-Lean does not inherit those guarantees
for C#, TypeScript, or Python.

## Depend on interfaces, not hidden implementation files

```yaml
components:
  - name: storage
    paths: ["src/storage/**"]
    effect: true
    exports: ["src/storage/api/**"]
```

Other components may depend on the exported paths. Calls, construction, inheritance
and type references to other storage files produce `BOUNDARY.internal`, naming both
ends of the dependency. Dependencies inside storage remain allowed. Tests in a separate
component follow the same boundary. Omit `exports` for unrestricted visibility; `[]`
exports nothing. Invalid shapes and duplicate component names fail validation.

C2 still governs which component edges are declared and permitted; exports constrain
which files those edges may target. The two policies apply together. Detection is
limited to dependencies the adapter emits; reflection, missing endpoints and undeclared
runtime links are not proven absent. This operationalizes the design principle in
[Parnas's information-hiding paper](https://www.cs.lafayette.edu/~gexia/cs301/resources/parnas.html).

## Select fewer tests only with complete evidence

```mermaid
flowchart TD
    Mutant[Mutated production line] --> Complete{Complete, valid call graph?}
    Complete -->|No| Files{Opted in and isolated file evidence valid?}
    Files -->|No| All[Run full suite and record reason]
    Files -->|Yes| Isolated[Run whole hitting files; nightly also transitive importers]
    Complete -->|Yes| Mapped{Changed region and test IDs resolved?}
    Mapped -->|No| All
    Mapped -->|Yes| Reverse[Find all reaching tests]
    Reverse --> Found{Any resolved tests?}
    Found -->|No| All
    Found -->|Yes| Selected[Run reaching tests and record reason]
```

`callsComplete: true` in `graph.json` is an adapter assertion covering all possible
calls, dispatch targets, callbacks, external dependencies and test entry points.
Every enabled language must supply it before the merged graph is complete. Missing or
false metadata, dangling edges, duplicate symbols, ambiguous test names, and unmapped
regions fall back to the full suite. The bundled adapters currently assert false, so
the default is the full suite.

[Isolated test files](workflow.md#select-isolated-node-test-files) use a separate
assumption. In a deterministic, independent process, execution is identical up
to the first evaluation of the active switch. A file that never evaluates that
switch cannot observe its replacement. This reasoning requires stable inputs,
independence from other files, and no direct use of the mutation environment
by the project. Observing one run cannot establish those properties. The policy
owner must opt in. A check of a change relies on the observed files alone.
The same reasoning leaves out a file in which the mutated expression always has its
original value: `a < b` and `a <= b` differ only when both are equal. A file
missing from them can only leave a mutant alive, which blocks, or leave a redundant new
test unreported; it cannot hide a survivor. The nightly run also includes the files that import the module, and the
gate checks the reported test identities again after each selected run.

Each mutation run writes `.gate/out/<language>/selection.json` (nightly uses
`.gate/nightly/<language>/selection.json`) with the mutant ID, selected names/files,
`fullSuite`, and a reason. The reason is also passed as `GATE_TEST_SELECTION_REASON`.
Empty `GATE_TEST_FILES` and `GATE_TESTS` mean **run every test**. The baseline suite
always runs in full. Selection is conditional on truthful, complete adapter evidence
and a test runner honoring this protocol, consistent with the assumptions required by
[safe regression selection research](https://digitalcommons.unl.edu/csetechreports/8/).

## Treat mutation evidence as evidence

C4 blocks failing tests, unwaived covered survivors and, with `uncovered: block`, changed lines that no test reaches. Whether a new test has a unique
mutant kill is left to the nightly run by default, because finding every killer of a mutant
means running every test that reaches it:

```yaml
tests:
  redundancy: report  # report (default), warn, block, or off
  regression: report  # the same values; for changes recorded as a fix
  uncovered: block    # the same values; for changed lines that no test reaches. Without it: report
```

With `warn` or `block`, a new test is compared with the tests that were there, and then with the other new
tests. Ten new tests that catch the same three mutants give nine findings, each naming
the test that is kept. Fewer than three shared kills are not reported, and the rows of a
parametrised test count as one test: a few sampled mutants cannot tell which boundary
case matters. With `regression`, the tests of a fix also run on the code before
it. A test that passes there too does not show the bug.

With `block` a check looks for every killer and enforces the strict admission policy; `warn` needs
acknowledgment. `report` and `off` leave it to `c-lean tests nightly` and `c-lean tests prune`. Neither
choice turns a sampled mutation result into a proof that a test has no value.
`tests prune` only lists review candidates and never deletes tests. Preserve useful
specification examples, regressions and properties even when sampled kills overlap.
This distinction follows from the empirical scope and limitations of
[Just et al.'s mutation study](https://homes.cs.washington.edu/~mernst/pubs/mutation-effectiveness-fse2014-abstract.html).

## Reproduce generated checks

```sh
dotnet run --project core/checks/Properties.Tests -c Release
dotnet run --project core/checks/Properties.Tests -c Release -- 20261204
python3 -m unittest discover -s core/checks -p 'check_*.py'
```

The deterministic generator checks interval translation, containment transitivity,
compatible API extension, graph-order invariance, duplicate-edge idempotence, effect
cycles, and conservative fallback when completeness is lost. Anchored examples also
require known failures so a constant “pass” implementation cannot satisfy the relations.
Failures print the seed, generated case and relation; replay the same seed to reproduce.
These checks use the testing approach introduced in
[Chen, Cheung and Yiu's metamorphic testing report](https://arxiv.org/abs/2002.12543).
