"""TS04: A test must not assert only on constants, on a value compared with itself, or on a value merely being present."""

from gate_python import assertion_strength, scopes, testing
from gate_python.findings import on_function
from gate_python.model import Analysis, Finding, FunctionInfo

RULE = "TS04"
WHAT = "and all of them hold for almost any code: a constant, a value against itself, or a value that is not None"
ADVICE = "Assert on the exact value or effect the code under test should produce"


def check(function: FunctionInfo, analysis: Analysis) -> list[Finding]:
    found = testing.assertions(function)
    if not testing.is_test(function) or not found:
        return []
    helped = testing.helper_assertions(function, scopes.scope_of(function, analysis.program))
    if helped or not all(assertion_strength.is_vacuous(node) for node in found):
        return []
    return [on_function(RULE, function, f"test {function.name} makes {len(found)} assertions, {WHAT}. {ADVICE}")]
