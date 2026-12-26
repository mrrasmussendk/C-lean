"""TS06: A test must not depend on the real clock, unseeded randomness, a remote host or a file it writes at a fixed path."""

from gate_python import repeatability, testing
from gate_python.findings import on_function
from gate_python.model import Analysis, Finding, FunctionInfo

RULE = "TS06"
ADVICE = "Use a fixed time, a seeded generator, a local replacement for the host, or a temporary directory"


def check(function: FunctionInfo, analysis: Analysis) -> list[Finding]:
    if not testing.is_test(function):
        return []
    found = repeatability.causes(function, analysis.program)
    if not found:
        return []
    return [on_function(RULE, function, f"test {function.name} depends on {', '.join(found)}. {ADVICE}")]
