"""How much an assertion shows: nothing about a value, only that a test double was called, or something real."""

import ast
import re
from typing import Mapping

INTERACTIONS = frozenset(
    {
        "assert_called",
        "assert_called_once",
        "assert_called_with",
        "assert_called_once_with",
        "assert_any_call",
        "assert_has_calls",
        "assert_not_called",
        "assert_awaited",
        "assert_awaited_once",
        "assert_awaited_with",
        "assert_awaited_once_with",
        "assert_any_await",
        "assert_has_awaits",
        "assert_not_awaited",
    }
)
CALL_RECORDS = frozenset(
    {"called", "call_count", "call_args", "call_args_list", "mock_calls", "method_calls", "await_count", "await_args"}
)
PRESENCE = frozenset({"assertIsNotNone"})
TRUTHS = frozenset({"assertTrue", "assertFalse"})
EQUALITIES = frozenset({"assertEqual", "assertIs", "assertEquals"})
LOOKUP = re.compile(r"_?(find|search|match|fullmatch|query|get|lookup|select)(_|$)")
SAME: Mapping[type[ast.cmpop], bool] = {ast.Eq: True, ast.Is: True}


def is_vacuous(assertion: ast.AST) -> bool:
    """Holds for almost any code: constants, a value against itself, or a value that is merely there."""
    match assertion:
        case ast.Assert(test=test):
            return _is_vacuous_condition(test)
        case ast.Call(func=ast.Attribute(attr=name), args=[value, *_]) if name in PRESENCE:
            return not _is_lookup(value)
        case ast.Call(func=ast.Attribute(attr=name), args=[value, *_]) if name in TRUTHS:
            return _is_vacuous_condition(value)
        case ast.Call(func=ast.Attribute(attr=name), args=[left, right, *_]) if name in EQUALITIES:
            return _says_nothing(left, right)
    return False


def _is_vacuous_condition(test: ast.expr) -> bool:
    match test:
        case ast.Compare(left=value, ops=[ast.IsNot()], comparators=[ast.Constant(value=None)]):
            return not _is_lookup(value)
        case ast.Compare(left=left, ops=[operator], comparators=[right]) if type(operator) in SAME:
            return _says_nothing(left, right)
        case ast.BoolOp(op=ast.And(), values=values):
            return all(_is_vacuous_condition(value) for value in values)
    return _is_constant(test)


def _is_lookup(value: ast.expr) -> bool:
    """`re.search(pattern, text)`, `jar.get("a")`: whether something is found is the result itself."""
    match value:
        case ast.Call(func=ast.Attribute(attr=name) | ast.Name(id=name), args=[_, *_]):
            return bool(LOOKUP.match(name))
    return False


def _says_nothing(left: ast.expr, right: ast.expr) -> bool:
    """Two constants, or one value twice. Calling a function twice is a check that it is repeatable, so it counts."""
    if _is_constant(left) and _is_constant(right):
        return True
    calls = any(isinstance(node, (ast.Call, ast.Await)) for node in ast.walk(left))
    return not calls and ast.dump(left) == ast.dump(right)


def _is_constant(value: ast.expr) -> bool:
    return isinstance(value, ast.Constant) or (
        isinstance(value, ast.UnaryOp) and isinstance(value.operand, ast.Constant)
    )


def is_interaction(assertion: ast.AST, names: set[str]) -> bool:
    """A check of what a double was called with: its own assert methods, or a comparison of its call record."""
    match assertion:
        case ast.Call(func=ast.Attribute(attr=name)):
            return name in INTERACTIONS
        case ast.Assert(test=test):
            return any(_is_call_record(node, names) for node in _compared(test))
    return False


def _compared(test: ast.expr) -> list[ast.expr]:
    match test:
        case ast.Compare(left=left, comparators=others):
            return [left, *others]
        case ast.UnaryOp(operand=value):
            return [value]
    return [test]


def _is_call_record(value: ast.expr, names: set[str]) -> bool:
    owners = {node.id for node in ast.walk(value) if isinstance(node, ast.Name)}
    records = [node for node in ast.walk(value) if isinstance(node, ast.Attribute) and node.attr in CALL_RECORDS]
    return bool(records) and bool(owners & names)
