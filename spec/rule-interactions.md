# Rule interactions

[Overview](../README.md) · [Rule definitions](rules.yaml) · [Specification](spec.md)

A rule violation and an incompatible policy are different things. Several rules may
correctly flag the same design; their fix guidance must leave a meaningful route to
compliance. An exemption from one rule does not automatically exempt every other rule.
This review covers all built-in rule IDs and their principal interactions.

## Decisions and compliant approaches

| Rules | Possible tension | Joint interpretation and approach |
| --- | --- | --- |
| SZ01, SZ02, SZ03, SZ05, SZ06, FR03, FR04 | Smaller functions can add helpers and call depth; long lines can disguise size | Extract meaningful responsibilities, use guard clauses and remove obsolete helpers. FR03 is a configurable per-change budget, not an instruction to inline necessary logic. FR04 and SZ06 remain report-level defaults. If a necessary refactor exceeds the budget, a human changes policy or reviews a conflict. |
| SZ04, CP01 | Grouping arguments can create long access chains | Use a coherent immutable input record; CP01 exempts data records. Do not invent a behavioural object graph just to reduce argument count. Joint case: `CP01/e1-data-records`. |
| AR01, FR01, FR02 | Splitting boolean-driven behaviour can produce unnecessary interfaces and forwarding methods | Let the caller select real behaviour; use a function or a strategy at a declared boundary when needed. A callback adapting an argument list is not a named layer. Joint case: `FR02/e4-anonymous-adapter`. |
| AR02, FX02, FX03, ER02 | Avoiding output parameters could encourage mutation or ambiguous null results | Return a value, tuple, record, or explicit optional/result type. Commands may update their own state without returning a query result. C#'s standard try-parse exception is local to AR02; other checks still apply. Joint cases: `AR02/c1-returns-value`, `AR02/c3-writes-own-state`, `AR02/e1-try-parse`. |
| FX01, FR02 | Effect boundaries require wrappers that otherwise look like pass-throughs | A direct effect-API wrapper inside an effect component is explicitly exempt from FR02. Moving that wrapper into a pure component still violates FX01. Joint case: `FR02/e3-effect-wrapper`. |
| ER01, ER03 | A handler must do more than log, but returning a failure flag is also discouraged | Rethrow, recover with a meaningful value, or return an explicit result type. A bare return after logging is not recovery. CLI exit codes are the process protocol; ER03 is an advisory heuristic for application functions. |
| DU01, TS03, FR02, FR03 | Removing duplication can add helper functions | Extract shared behaviour, not a chain of forwarding wrappers. DU01 concerns production; TS03 applies the same model to tests with its own limit. Shared helpers have real callers; FR03 counts production functions with exactly one caller. |
| DC01, TS01, TS02, TS03 | Tests call helpers, while dead-code rules require production references | DC01 applies to production symbols, not test helpers. An assertion in a directly called same-file helper satisfies TS01. Assert on production behaviour, not only a stub's configured value. Joint case: `TS01/e1-helper`. |
| DC02, DC03, NM01 | Constants and domain names can be obscured by excessive explanation or computed replacements | Use domain names and named constants, including constant tables. Prose explaining intent is not commented-out code. Renaming a constant to the glossary's term does not require replacing useful data with computation. |
| TS04, TS05, TS02 | A presence check, a check of a call and a check of a stub's value are each weak on their own | The rules look at all assertions of a test together, so a weak one beside a real one is fine. TS02 is about values a double returns, TS05 about calls it received, TS04 about checks that hold for any code. TS05 stays a report: for a message that is sent, the call is the behaviour. |
| TS06, FX01 | FX01 moves time and chance to the edge of production code, and a test still has to supply them | Pass a fixed time or a seeded generator to the code that takes them as parameters. TS06 looks at tests only and FX01 at production only. |
| HD01, HD02, HD03 | Suppression, test changes and new policy files can resemble forbidden gate edits | A suppression needs its complete approved metadata. Declare existing test edits in the change record and deletions in `tests.delete`. HD02 allows implementers to create their own record. Gate configuration, agent instructions and hooks, and existing records stay protected, also from commits an implementer co-authored. |
| GR01, FX01, CP01 | Resolved calls and effect isolation can require knowledge across components | Annotate collaborator types, map effect APIs to effect components, and pass the needed collaborator directly. Imported external symbols are distinct from unresolved local calls. GR01 is Python-specific; runtime trace evidence complements the static graph. |

## Contracts and rule policy

| Interaction | Resolution |
| --- | --- |
| C1/C2 vs HD02 | Commit the record and any model change before implementation. Either `require_human_approval: true` or a GitHub review policy requires a non-implementer to commit approval first. |
| C4 vs TS01/TS02 | An assertion is necessary but does not prove a new test adds value. Test admission checks survivors, and leaves absent marginal mutant kills to the nightly run by default. `tests.redundancy: block` opts into strict admission. A lack of unique sampled kills does not prove a specification, regression or property test is redundant. |
| C4.regression vs HD03 | A fix has to bring a test that fails on the old code, while existing tests may not change undeclared | Add a test, or declare the one to correct in the change record. Either satisfies C4.regression. |
| C4.redundant vs C4.survivor | One finding asks for fewer tests, the other for more kills | Strengthen the test that the survivor message names. A stronger assertion removes the survivor without adding a test. |
| C4 pruning vs HD03 | `tests prune` only lists candidates. Declare any test deletion in the record before implementation. |
| C5 vs deterministic rules | The judge remains advisory and cannot override deterministic blocking findings. |
| C6 vs severity | Warnings block until acknowledged; report findings do not. Baselines deliberately downgrade matching findings. Off applies to individual rules, not a claim that omitted contracts passed. |
| Selected stages vs complete gate | A stage is a diagnostic scope. Only the complete CI check evaluates the full policy. |
| Fitness min/max/ratchet | `min > max` is rejected. Fixed limits and ratchets all apply when a base is available. If policy raises a minimum above an up-forbidden baseline, for example, the policy owner must reconcile the limits. Missing base evidence skips the ratchet; it does not prove improvement. |

## What the checks establish

The neutral cases name multiple rule IDs where one compliant example must satisfy
several checks. They run through each native analyzer. `check_rule_consistency.py`
checks the specification table, machine-readable definitions, rule headers, core
explanations/defaults, this review's ID coverage, and the CLI reference.

The corpus cannot prove the satisfiability of arbitrary threshold combinations,
source programs, or external commands. In particular, two repository plugins can
require opposite values or patterns without exposing enough semantics for the gate
to detect that in advance. The explicit `c-lean conflict` path remains necessary.

## Changing a decision

Add a neutral counterexample first. Update the definition, interaction decision,
implementation and fixtures together. Do not hide a conflict by adding arbitrary
statements to evade FR02, packing code onto one line to evade SZ01, changing a boolean
to a string solely to evade AR01, or disabling another rule without policy approval.

## Declared extension policies

| Policies | How they combine |
| --- | --- |
| FX01 and `pure` | FX01 permits orchestration through effect wrappers; `pure: true` additionally forbids transitive effects and rejects unknown evidence. Components opt into this stronger promise. |
| C2 and `exports` | C2 governs allowed component edges; exported path globs restrict which files those edges may target. Internal collaboration inside the component is unaffected. |
| Fitness bounds and ratchets | Enforced bounds on a shared metric intersect; an impossible intersection names both conflicting constraints. Advisory/off bounds impose no obligation. |
| API compatibility and extensions | Existing accepted inputs and output promises remain valid; new operation IDs and optional appended parameters extend the interface. Examples check implementations separately. |
| Test selection and mutation evidence | Incomplete call graphs run all tests; a lack of a unique sampled kill remains advisory unless explicitly configured otherwise. |

These checks resolve contradictions in their declared models. They cannot establish
that arbitrary repository rule programs never conflict. See [the models and research](../docs/theory.md).
