"""TS05: A test must not assert only on the calls its test doubles received."""

from gate_python import assertion_strength, scopes, testing
from gate_python.findings import on_function
from gate_python.model import Analysis, Finding, FunctionInfo

RULE = "TS05"
WHAT = "all on the calls its test doubles received"
ADVICE = "Also assert on what the code under test returned or changed, unless the call itself is the behaviour"


def check(function: FunctionInfo, analysis: Analysis) -> list[Finding]:
    found = testing.assertions(function)
    if not testing.is_test(function) or not found:
        return []
    scope = scopes.scope_of(function, analysis.program)
    names = testing.doubles(function, scope)
    if testing.helper_assertions(function, scope) or not all(
        assertion_strength.is_interaction(node, names) for node in found
    ):
        return []
    return [on_function(RULE, function, f"test {function.name} makes {len(found)} assertions, {WHAT}. {ADVICE}")]
