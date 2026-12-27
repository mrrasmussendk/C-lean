"""The further mutants of `tests.mutants: thorough`: values, filters, operands and calls that a weak test does not notice."""

import ast
from itertools import chain
from typing import Mapping

from gate_python.mutated_parts import CONDITION, Part, parts_of, varies

NUMBER = "NumberLiteral"
STRING = "StringLiteral"
ARITHMETIC = "ArithmeticOperator"
ASSIGNMENT = "AssignmentOperator"
MEMBERSHIP = "EqualityOperator"
OPERAND = "LogicalOperator"
METHOD = "MethodExpression"
ALWAYS = "True"
MEMBERSHIPS: Mapping[type[ast.cmpop], ast.cmpop] = {
    ast.In: ast.NotIn(),
    ast.NotIn: ast.In(),
    ast.Is: ast.IsNot(),
    ast.IsNot: ast.Is(),
}
WEAKER: Mapping[type[ast.operator], ast.operator] = {ast.Mod: ast.Div(), ast.FloorDiv: ast.Div(), ast.Pow: ast.Mult()}
OPPOSITES: Mapping[str, str] = {
    "min": "max",
    "max": "min",
    "any": "all",
    "all": "any",
    "floor": "ceil",
    "ceil": "floor",
    "upper": "lower",
    "lower": "upper",
    "startswith": "endswith",
    "endswith": "startswith",
    "lstrip": "rstrip",
    "rstrip": "lstrip",
}
WRAPPERS = frozenset(["sorted", "abs", "round", "set", "list", "reversed", "int", "str"])


def more_parts_of(node: ast.AST) -> list[Part]:
    """The usual parts of the node, then the further ones."""
    return [*parts_of(node), *_conditions(node), *_operators(node), *_calls(node), *_opposites(node), *_literals(node)]


def fixed_text(nodes: list[ast.AST]) -> set[int]:
    """The literals that are no value of the program: documentation, pieces of an f-string, patterns and error messages."""
    owners = (ast.JoinedStr, ast.MatchValue, ast.Raise, ast.Assert)
    held = chain.from_iterable(_literals_below(node) for node in nodes if isinstance(node, owners))
    alone = [found for node in nodes if isinstance(node, ast.Expr) for found in _documentation(node.value)]
    return {id(node) for node in [*held, *alone]}


def _documentation(value: ast.expr) -> list[ast.AST]:
    return [value] if isinstance(value, ast.Constant) and isinstance(value.value, str) else []


def _literals_below(node: ast.AST) -> list[ast.AST]:
    """An assertion is code of its own; only its message is text."""
    root = node.msg if isinstance(node, ast.Assert) else node
    below = [found for found in ast.walk(root) if isinstance(found, ast.Constant)] if root else []
    return [found for found in below if not isinstance(found.value, bool)]


def _conditions(node: ast.AST) -> list[Part]:
    match node:
        case ast.If(test=test) | ast.IfExp(test=test) if varies(test):
            return [Part(CONDITION, test, text=ALWAYS)]
        case ast.comprehension(ifs=filters):
            return [Part(CONDITION, test, text=ALWAYS) for test in filters if varies(test)]
    return []


def _operators(node: ast.AST) -> list[Part]:
    match node:
        case ast.Compare(left=left, ops=[operator], comparators=others) if type(operator) in MEMBERSHIPS:
            return [_replaced(MEMBERSHIP, node, ast.Compare(left, [MEMBERSHIPS[type(operator)]], others))]
        case ast.BinOp(left=left, op=operator, right=right) if type(operator) in WEAKER and not _is_format(left):
            return [_replaced(ARITHMETIC, node, ast.BinOp(left, WEAKER[type(operator)], right))]
        case ast.BoolOp(op=operator, values=values):
            return [_replaced(OPERAND, node, _without(index, operator, values)) for index in range(len(values))]
        case ast.AugAssign(op=ast.Add() | ast.Sub(), value=value):
            return [_replaced(ASSIGNMENT, value, ast.UnaryOp(ast.USub(), value))]
    return []


def _is_format(left: ast.expr) -> bool:
    """`"%s" % name` fills in a text."""
    return isinstance(left, ast.JoinedStr) or (isinstance(left, ast.Constant) and isinstance(left.value, (str, bytes)))


def _without(index: int, operator: ast.boolop, values: list[ast.expr]) -> ast.expr:
    rest = [*values[:index], *values[index + 1 :]]
    return ast.BoolOp(operator, rest) if len(rest) > 1 else rest[0]


def _calls(node: ast.AST) -> list[Part]:
    """A conversion that is left out: `name.lower()` becomes `name`, and `sorted(names)` becomes `names`."""
    match node:
        case ast.Call(func=ast.Attribute(value=value), args=[], keywords=[]):
            return [_replaced(METHOD, node, value)]
        case ast.Call(func=ast.Name(id=name), args=[value, *_]) if name in WRAPPERS and not isinstance(
            value, ast.Starred
        ):
            return [_replaced(METHOD, node, value)]
    return []


def _opposites(node: ast.AST) -> list[Part]:
    """A call of the function that does the reverse: `min(prices)` becomes `max(prices)`."""
    match node:
        case ast.Call(func=ast.Name(id=name) as called) if name in OPPOSITES:
            return [_replaced(METHOD, called, ast.Name(OPPOSITES[name]))]
        case ast.Call(func=ast.Attribute(value=value, attr=name) as called) if name in OPPOSITES:
            return [_replaced(METHOD, called, ast.Attribute(value, OPPOSITES[name]))]
    return []


def _literals(node: ast.AST) -> list[Part]:
    match node:
        case ast.Constant(value=bool()):
            return []
        case ast.Constant(value=int() | float() as value):
            return [_replaced(NUMBER, node, ast.Constant(other)) for other in (value + 1, value - 1)]
        case ast.Constant(value=str() as text):
            return [_replaced(STRING, node, ast.Constant("" if text else "mutated"))]
    return []


def _replaced(mutator: str, node: ast.expr, other: ast.expr) -> Part:
    return Part(mutator, node, text=f"({ast.unparse(other)})")
