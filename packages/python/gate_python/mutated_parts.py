"""The conditions, calls and return values that a mutant replaces as a whole, where no operator need be involved."""

import ast
from dataclasses import dataclass
from typing import Mapping

from gate_python.logcalls import is_log_call

CONDITION = "ConditionalExpression"
CALL = "CallStatement"
RETURN = "ReturnValue"
REPLACEMENTS: Mapping[str, str] = {CONDITION: "False", CALL: "None", RETURN: "None"}
PLATFORM = frozenset(["version_info", "platform", "TYPE_CHECKING"])


@dataclass(frozen=True)
class Part:
    """An expression that a mutant replaces, whether it is a log call, and what comes in its place."""

    mutator: str
    node: ast.expr
    logs: bool = False
    text: str = ""


def parts_of(node: ast.AST) -> list[Part]:
    match node:
        case ast.If(test=test) | ast.While(test=test) | ast.IfExp(test=test) if varies(test):
            return [Part(CONDITION, test)]
        case ast.Expr(value=ast.Call() | ast.Await(value=ast.Call()) as value):
            return [Part(CALL, value, _logs(value))]
        case ast.Return(value=ast.expr() as value) if not _is_empty(value):
            return [Part(RETURN, value)]
    return []


def varies(test: ast.expr) -> bool:
    """Not a constant, and not a question about the platform: one machine sees only one answer to that."""
    names = [node.attr if isinstance(node, ast.Attribute) else getattr(node, "id", "") for node in ast.walk(test)]
    is_name_of_system = ast.unparse(test).startswith("os.name")
    return not isinstance(test, ast.Constant) and not is_name_of_system and PLATFORM.isdisjoint(names)


def _logs(value: ast.expr) -> bool:
    call = value.value if isinstance(value, ast.Await) else value
    return isinstance(call, ast.Call) and is_log_call(call.func)


def _is_empty(value: ast.expr) -> bool:
    """None already, or a truth value, which has a mutant of its own."""
    return isinstance(value, ast.Constant) and (value.value is None or isinstance(value.value, bool))
