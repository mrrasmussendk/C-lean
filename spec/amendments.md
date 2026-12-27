# Amendments found by self-hosting

"If the gate's own code cannot satisfy a rule without contortion, that is evidence
against the rule. The rule or its default is changed in the spec, with the case
recorded in the corpus." Each entry below is such a case. The accepted implementation decisions are now
reflected in `spec.md`, `rules.yaml`, and the [interaction review](rule-interactions.md).
Historical open questions below are labelled separately from current behaviour.

## FR02 exempts effect wrappers

FX01 allows effect APIs only inside effect components, so the rest of the code reaches
the console, the file system or the clock through a function there. The thinnest such
function is one call that forwards its parameters: exactly what FR02 forbids. The core,
the harness and all three packages hit this.

**Change:** a function in an effect component whose one call is an effect API is not a
pass-through. Corpus case: `FR02/e3-effect-wrapper`.

## Cross-language readings: current status

- **FR02 and anonymous functions — resolved.** C#, TypeScript and Python exempt
  anonymous forwarding callbacks. Neutral case: `FR02/e4-anonymous-adapter`.
- **FR02 and one-line predicates — intentional.** A named forwarding-only predicate
  can still be reported. The effect-wrapper exemption is narrow; do not add arbitrary
  statements merely to avoid it.
- **DC03 and constant tables — resolved.** Named constant collection initializers
  name their numeric elements; see the cases below.
- **DC02 and prose — heuristic.** Language parsers differ; ordinary prose is not
  intended to be code. Counterexamples belong in the neutral corpus.
- **GR01 — resolved for untyped receivers.** The Python rule reports both unresolved
  and untyped targets. Imported external symbols are distinct from unresolved calls.
- **GR01 while a change is being made — resolved.** An agent often writes a call one edit
  before the function it names. The hook after an edit held it up for that, so it now
  leaves such a finding to the finish check. The definition also says to annotate every
  parameter: an agent that read the old one annotated only after it was sent back.
- **AR02 — language-specific syntax.** C# has the try-parse exception; Python and
  TypeScript use optional/result values instead.
- **Graph — representation detail.** Packages may use different symbol nodes for
  interface references. Contracts compare component edges; symbol-schema and graph
  fixtures remain the compatibility tests.

The joint-rule corpus cases and `tools/check_rule_consistency.py` guard these decisions.
They do not prove that every possible program or custom policy is satisfiable.

## Additions the spec did not have

Made so that the gate needs no other tool; each is specified in `native-contract.md`.

- **`mutants` and `instrument`** on every native package, and the mutation run, test
  selection and trace collection in the core. The spec named Stryker.NET, StrykerJS,
  mutmut and OpenTelemetry; none is used. The mutation report is still written in the
  Stryker schema and traces as OTLP spans, so those tools' output remains readable.
- **Coverage without a coverage tool.** Mutants are compiled in behind a switch, and
  the switched code reports which mutants a run reaches. A mutant no test reaches is
  `NoCoverage`; what that does to the change is under "Changes from a benchmark of real bugs". Where a package cannot switch a mutant, it is applied by replacing bytes
  and then cannot be told apart from an uncovered one: it blocks if it survives.
- **Conservative test selection.** Static reverse reachability is used only when adapters
  explicitly assert call completeness and the changed region/test identifiers resolve.
  Otherwise every test runs and the selection reason is recorded. Bundled adapters
  leave completeness false; dynamic dispatch is not silently treated as resolved.
- **`c-lean tests nightly`**, `tests.commands` and `tests.setup` in `gate.yaml`, the
  `context` of a mutant (logging, guard) for the ignore list, and `core_logic: true`
  on a component.
- **The trace check sees component edges, not spans.** The instrumenter records each
  distinct pair once; the core writes one parent and one child span per pair.

## Changes from the first real comparison

An agent wrote a bowling game under the gate and another without it. The gated code
passed every rule; reading it showed four things the rules got wrong or missed.

- **DC03 allows a named constant table.** A rack of pins written as data,
  `PIN_ROWS = ((7, 8, 9, 10), (4, 5, 6), (2, 3), (1,))`, tripped DC03, and the agent
  replaced it with a nine-line function that computes it. A number that is an element
  of a collection literal in a named constant's initializer is now named by the
  constant. Cases `DC03/e3-constant-table`, `DC03/v4-table-in-a-variable`.
- **ER01 is not satisfied by leaving.** A handler that printed and then did a bare
  `return` passed, while the same handler without the `return` was flagged. Statements
  that only transfer control without a value no longer count as handling. This is
  stricter and will flag some honest retry loops; the fix there is to return an explicit result
  the caller checks, recover meaningfully, or rethrow; a failure flag may trigger ER03. Case `ER01/v4-log-then-leave`.
- **SZ02 counts comprehension and query clauses.** Logic packed into nested generator
  expressions was invisible to the complexity measure. Cases
  `SZ02/v4-comprehension-clauses`, `SZ02/e3-one-comprehension`.
- **SZ06, line length, is new.** SZ01 counts lines, so long lines were the way under
  it. As a new rule it ships at report level (limit 120) and is promoted only after it
  has been measured.
- **The change record carries acceptance criteria.** The gated game was correct, far
  too easy and missing features, and nothing showed that. `acceptance:` in
  `changes/<id>.yaml` lists what the change must do; it is covered by the approval digest and
  `c-lean check` prints each item for the reviewer. The gate does not decide them.
- **The agent is told what to do, not what a violation looks like.** The generated rules table
  copied the definitions, which are written for whoever implements a check. Each rule in
  `rules.yaml` now also has an `instruction`: one or two sentences in the imperative, with the
  repository's own limit. The definitions, and what the rules enforce, are unchanged.
- **C-Lean can hold the loop itself.** Hooks depend on what each agent offers, and tidy code is
  not yet right code. `c-lean run` starts Claude Code, Codex or OpenCode from outside, requires
  each acceptance check to fail before the work, and runs the checks itself after every round.
  `before: pass` marks a check that guards existing behaviour and is covered by the approval digest.
  `c-lean plan` has an agent write the record and its checks from a task first, under the same rules.
  `--scenarios` accepts only criteria in the form given, when, then, each with a check. The three
  are joined into the description, which the approval digest covers.

## Changes from twelve benchmark runs

Six of them used `c-lean run`, over five or six steps each. The code broke no rule, and passed about as many
hidden tests as without the loop.

- **Checks of earlier changes keep counting.** Two of the six runs broke at the last step what a check of the first
  step had proved, because only the current record's checks ran. `c-lean run` now runs all of them, and `replaces`
  names those that a change ends on purpose.
- **Open questions come before the work.** Three runs stopped halfway on an example that contradicts the task's rules.
  `c-lean plan` has the examples worked out first and prints what is unclear, and `c-lean run` waits for the answers.
- **DC03 allows records in a named table.** `RELICS = {"intact": Relic(0.26, 20)}` tripped it, and the agent rewrote
  the records as bare tuples, which say less. A record outside a table still names nothing. Cases
  `DC03/e4-table-of-records`, `DC03/v5-record-outside-a-table`.

## Hooks first, the loop as an option

Fourteen runs compared three set-ups on the same two problems: plain instructions, the hooks, and
`c-lean plan` with `c-lean run`.

- **The hooks are the recommended way to work.** Hooks and loop both left no violations, against 3 to 12 per run with
  instructions alone. The hooks took 6 to 10% more tokens (one run per problem), the loop 2.2 to 2.5 times as many
  (three runs per problem). Neither passed clearly more hidden tests.
- **Running the check is what matters, not who starts it.** The loop has no hooks, and its agents ran `c-lean check`
  themselves. The benchmark's agents were stand-ins that started the edit check by hand, so the figures say what the
  check does, not what one agent program adds.
- **Claude Code and OpenCode differed at the finish only.** Given the same scripted model, both refused the protected
  file and returned the findings of an edit, also in a subagent. A file written through the shell was caught by the
  finish check in Claude Code (2.1.358) and by nothing in OpenCode (1.19.6). The OpenCode plugin now has a finish check
  too. It works in the terminal app and the server, not with `opencode run`, which exits first.

## Structure at the finish

Two more runs added a small structure to the hooks: an entry file, a component for the logic without effects and one for
files, with a fixed layout. One run per problem, so only large differences count.

- **The code was organised better, not proven to work better.** One 786-line file became 20 files. Hidden tests: 331 of 336
  and 74 of 80, against 329 and 71 with hooks alone and 331 and 70.7 with instructions alone. The three extra tests turn on
  one decision about one item that earlier runs also got right without a structure.
- **Later steps rewrote as much old code as before**, and there was 18 and 57% more code. Tokens were about the same.
- **The declared structure guided the agents; the check never had to act.** It still belongs at the finish: layout and
  dependency rules ran only in the full check, so an agent could hand in a forbidden import without hearing of it.

## Evidence-backed extension policies

See [theory and guarantees](../docs/theory.md) for the implemented models and primary
sources. Added: interval contradiction witnesses, scalar API variance checks, shared
implementation examples, may-effect propagation with explicit unknowns, exported-path
boundaries, and deterministic metamorphic regression checks. C4 redundancy is advisory
by default; strict enforcement is explicit policy. These changes do not assert universal
rule consistency, full language-level effect typing, or proof of arbitrary behavior.

## The time of a full check

One change to a project with 179 test files and 69 mutants took 9 min 27 s on four cores, and 25 min on a CI runner.
The findings and the status of every mutant are the same after these changes; the check took 4 min 9 s.

- **The JavaScript and TypeScript tracer was the largest cost.** It switched the async context twice on every call. It now
  does so only when a call crosses components: the instrumented suite went from 4 min 32 s to about 1 min 30 s.
- **A mutant stops when no further test can change a finding**, where test files are isolated. Together the mutant runs
  took 81 s instead of 347 s. This holds the cost down when many test files import the changed module.
- **A blocked change runs no mutants.** That change had three records and could not merge whatever its tests said. The
  default check now says so in 1 min 50 s (`C4.deferred`).

Changes to a module that most test files import still took hours: 127 mutants, 37 of them survivors, took almost 3 hours
on a CI runner. A survivor runs every selected file. On four cores that check now takes 13 min 40 s, with the same findings.

- **A check runs only the files that reached the mutant.** Importers that never evaluate it were most of the selection:
  19,951 file runs at most before, 4,462 after. The nightly run keeps the importers.
- **A file in which a mutant never changes a value is left out**, down to 3,278 file runs. A survivor such as `<=` for `<`
  on distances that are never equal needs no run at all.

## The runtime budget is removed

`C4.budget` blocked a change whose suite took over five seconds longer. It says nothing about whether the change is right,
and it blocked for the wrong reasons:

- A change to the rules of a game gave one simulated run more to compute. It was 8.35 s over, although its 34 new tests take
  0.08 s, and that was the only block.
- Durations are clock times on a shared machine. One commit was over the budget in one run and within it in the next.

`tests.runtime_budget_seconds` in an existing `gate.yaml` has no effect.

## An advisory question no longer takes most of the check

A change of 128 production lines had 132 mutants and still took 34 minutes on a CI runner. Each mutant was selected for 27 test
files on average, one of which takes 25 s. All 132 were killed, but a kill by a new test did not stop the run: the remaining
files were needed to say whether that test was the only killer, which was reported and never blocked.

- **Any kill settles a mutant** unless `tests.redundancy` is `warn` or `block`. The nightly run still answers the other question.
- **The test files of the change run first.** They reached 129 of the 132 mutants.

The mutants of that change now take 2 min 9 s on four cores, and all 132 are still killed.

## Changes from a benchmark of real bugs

[The benchmark](../bench/bugs/README.md) has 122 bugs that green tests miss, and the correct code as a control.

- **A changed line that no test reaches now blocks.** It was reported only, so a change with no test for a branch could merge while one with a
  weak test for it could not. `c-lean init` writes `tests.uncovered: block`. A repository without the setting keeps the report, so an update stops nobody.
- **DC03 is a report by default.** It stopped 60 of the 122 correct solutions, more than any other rule, and rests on taste. An existing `gate.yaml`
  names its severity and keeps it.
- **`tests.mutants: thorough`** adds mutants of values, filters, operands and calls in Python. It is opt-in, because it also stops more correct code.
- **The check after an edit works out types for the edited file only.** The Python adapter worked them out for the whole project and dropped the rest.
  It still parses every file, because a name can be defined or used anywhere.
- **Survivors that no test can kill are still left to a human.** In 23 of the 35 correct solutions that were stopped, no input showed a difference. Most of
  these mutants are in a guard or a boundary that the rest of the function makes redundant. A rule on syntax cannot tell them from the real gaps in
  10 others, so none was added.
