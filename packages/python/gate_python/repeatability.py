"""What makes a test give another result on another day or machine: time, chance, remote hosts and fixed paths."""

import ast
import re
from typing import Callable, Iterator

from gate_python import effect_apis, effect_uses
from gate_python.model import FunctionInfo, Located, Module, Program, Scope
from gate_python.resolve import qualified_of
from gate_python.scopes import function_nodes

FAKE_CLOCKS = ("freezegun", "time_machine")
FAKE_NETWORKS = ("responses", "requests_mock", "respx", "vcr", "httpretty", "pook")
SEEDS = ("random.seed",)
SEEDED = ("random.Random",)
REMOTE = re.compile(r"(https?|ftp)://(?!localhost|127\.|\[::1\]|0\.0\.0\.0)")
VERBS = ("get", "post", "put", "patch", "delete", "head", "options", "request")
REQUESTS = frozenset(
    [
        *(f"{library}.{verb}" for library in ("requests", "httpx") for verb in VERBS),
        "httpx.stream",
        "urllib.request.urlopen",
        "urllib.request.urlretrieve",
    ]
)
WRITE_MODES = frozenset("wax+")
PATH_TYPES = ("pathlib.Path",)
PATH_WRITES = frozenset({"write_text", "write_bytes"})
OPENERS = ("builtins.open", "io.open")


def causes(function: FunctionInfo, program: Program) -> list[str]:
    """The APIs, in source order and without repeats, that keep the test from being repeatable."""
    nodes = function_nodes(function, program)
    module = program.modules[function.path]
    found = [
        *([] if _uses(module, FAKE_CLOCKS) else _effects(function, program, effect_apis.CLOCK)),
        *([] if _is_seeded(nodes) else _each(nodes, _chance)),
        *([] if _uses(module, FAKE_NETWORKS) else _each(nodes, _remote)),
        *_each(nodes, _fixed_write),
    ]
    return list(dict.fromkeys(found))


def _each(nodes: list[Located], names: Callable[[Located], list[str]]) -> list[str]:
    return [name for item in nodes for name in names(item)]


def _effects(function: FunctionInfo, program: Program, group: str) -> list[str]:
    return [use.api for use in effect_uses.in_function(function, program) if use.group == group]


def _chance(item: Located) -> list[str]:
    """Unique names from uuid and secrets are left out: they differ between runs and rarely decide a result."""
    match item.node:
        case ast.Call(func=func):
            name = qualified_of(func, item.scope)
            return [name] if name.startswith("random.") else []
    return []


def _is_seeded(nodes: list[Located]) -> bool:
    calls = [(qualified_of(item.node.func, item.scope), item.node) for item in nodes if isinstance(item.node, ast.Call)]
    return any(name in SEEDS or (name in SEEDED and call.args) for name, call in calls)


def _uses(module: Module, libraries: tuple[str, ...]) -> bool:
    return any(name.split(".")[0] in libraries for name in _imported(module))


def _imported(module: Module) -> Iterator[str]:
    for node in ast.walk(module.tree):
        match node:
            case ast.Import(names=names):
                yield from (alias.name for alias in names)
            case ast.ImportFrom(module=str() as name):
                yield name


def _remote(item: Located) -> list[str]:
    match item.node:
        case ast.Call(func=func, args=[ast.Constant(value=str() as address), *_]) if REMOTE.match(address):
            name = qualified_of(func, item.scope)
            return [f"{name}({address!r})"] if name in REQUESTS else []
    return []


def _fixed_write(item: Located) -> list[str]:
    match item.node:
        case ast.Call(func=func, args=[ast.Constant(value=str() as path), ast.Constant(value=str() as mode), *_]):
            opens = qualified_of(func, item.scope) in OPENERS and bool(WRITE_MODES & set(mode))
            return [f"open({path!r}, {mode!r})"] if opens else []
        case ast.Call(func=ast.Attribute(value=ast.Call(func=made, args=[ast.Constant(value=str() as path)]), attr=attr)):
            writes = attr in PATH_WRITES and _makes_path(made, item.scope)
            return [f"Path({path!r}).{attr}"] if writes else []
    return []


def _makes_path(made: ast.expr, scope: Scope) -> bool:
    return qualified_of(made, scope) in PATH_TYPES
