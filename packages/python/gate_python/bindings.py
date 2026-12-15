"""What the names at the top of a module stand for, and where a dotted name leads inside the root."""

import ast
import builtins
from typing import Mapping

from gate_python.model import Module, Program
from gate_python.syntax import own_nodes

BUILTINS = frozenset(dir(builtins))
MAX_HOPS = 8
STAR = "*"


def module_bindings(module: Module) -> dict[str, str]:
    return dict(pair for node in own_nodes(module.tree) for pair in bound_names(node, module))


def bound_names(node: ast.AST, module: Module) -> list[tuple[str, str]]:
    match node:
        case ast.Import(names=names):
            return [_plain_import(alias) for alias in names]
        case ast.ImportFrom(names=names):
            origin = _origin(node, module)
            prefix = f"{origin}." if origin else ""
            return [(alias.asname or alias.name, prefix + alias.name) for alias in names]
        case ast.FunctionDef(name=name) | ast.AsyncFunctionDef(name=name) | ast.ClassDef(name=name):
            return [(name, f"{module.name}.{name}")]
        case ast.Name(id=name, ctx=ast.Store()):
            return [(name, f"{module.name}.{name}")]
    return []


def all_bindings(modules: list[Module]) -> dict[str, dict[str, str]]:
    """The bindings of every module by path, with what each `from x import *` brings in from a module under the root."""
    by_name = {module.name: module for module in modules}
    tables = {module.path: module_bindings(module) for module in modules}
    starred = [module for module in modules if any(_is_star_import(node) for node in own_nodes(module.tree))]
    for _ in range(MAX_HOPS if starred else 0):
        tables = tables | {module.path: _with_stars(module, tables, by_name) for module in starred}
    return tables


def _with_stars(module: Module, tables: dict[str, dict[str, str]], by_name: dict[str, Module]) -> dict[str, str]:
    """The module's own bindings over the public names of the modules it imports everything from.

    A star import from outside the root stays in the table under `*`: any name may come from there.
    """
    origins = [_origin(node, module) for node in own_nodes(module.tree) if _is_star_import(node)]
    inside = [by_name[origin] for origin in origins if origin in by_name]
    brought = dict(pair for target in inside for pair in _exported(target, tables[target.path]))
    outside = {STAR: origin for origin in origins if origin not in by_name}
    own = {name: bound for name, bound in tables[module.path].items() if name != STAR}
    return {**brought, **own, **outside}


def _is_star_import(node: ast.AST) -> bool:
    return isinstance(node, ast.ImportFrom) and any(alias.name == STAR for alias in node.names)


def _exported(target: Module, table: dict[str, str]) -> list[tuple[str, str]]:
    """What `import *` takes from the module: the names in a literal __all__, else every name without an underscore."""
    listed = [name for node in own_nodes(target.tree) for name in _all_names(node)]
    public = [name for name in table if not name.startswith("_") and name != STAR]
    return [(name, table.get(name, f"{target.name}.{name}")) for name in (listed or public)]


def _all_names(node: ast.AST) -> list[str]:
    match node:
        case ast.Assign(targets=[ast.Name(id="__all__")], value=ast.List(elts=parts) | ast.Tuple(elts=parts)):
            return [part.value for part in parts if isinstance(part, ast.Constant) and isinstance(part.value, str)]
    return []


def _plain_import(alias: ast.alias) -> tuple[str, str]:
    if alias.asname:
        return (alias.asname, alias.name)
    top = alias.name.split(".")[0]
    return (top, top)


def _origin(node: ast.ImportFrom, module: Module) -> str:
    if node.level == 0:
        return node.module or ""
    package = module.path.split("/")[:-1]
    base = package[: len(package) - (node.level - 1)]
    return ".".join([*base, *([node.module] if node.module else [])])


def imported_paths(module: Module, program: Program) -> set[str]:
    """Files named by static imports in any scope, including unused and side-effect imports."""
    paths = {path for node in ast.walk(module.tree) for path in _imported(node, module, program)}
    return paths - {"", module.path}


def _imported(node: ast.AST, module: Module, program: Program) -> list[str]:
    if isinstance(node, ast.Import):
        return [_module_path(alias.name, program) for alias in node.names]
    if not isinstance(node, ast.ImportFrom) or node.level > len(module.path.split("/")):
        return []
    origin = _origin(node, module)
    parent = _module_path(origin, program)
    # A name imported from a package may itself name a submodule. Otherwise the
    # dependency is on the file exporting it, including for a star import.
    prefix = f"{origin}." if origin else ""
    return [_module_path(prefix + alias.name, program) or parent for alias in node.names]


def _module_path(name: str, program: Program) -> str:
    """Prefer root-relative imports, then check the conventional src/ layout."""
    if name in program.paths or in_root(name, program):
        return program.paths.get(name, "")
    return program.paths.get(f"src.{name}", "")


def static_name(node: ast.expr, table: Mapping[str, str]) -> str:
    """The dotted name an expression in a class header stands for, from the module's bindings alone."""
    match node:
        case ast.Name(id=name):
            return table.get(name, f"builtins.{name}" if name in BUILTINS else "")
        case ast.Attribute(value=value, attr=attr):
            base = static_name(value, table)
            return f"{base}.{attr}" if base else ""
        case ast.Subscript(value=value):
            return static_name(value, table)
    return ""


def in_root(qualified: str, program: Program) -> bool:
    return qualified.split(".")[0] in program.namespaces


def canonical(qualified: str, program: Program) -> str:
    """Follows re-exports until the name is the one its definition has."""
    current = qualified
    for _ in range(MAX_HOPS):
        following = _hop(current, program)
        if following == current:
            return current
        current = following
    return current


def _hop(qualified: str, program: Program) -> str:
    if qualified in program.functions or qualified in program.classes:
        return qualified
    module, rest = split_module(qualified, program)
    if not module or not rest:
        return qualified
    bound = program.bindings[program.paths[module]].get(rest[0], "")
    if not bound or bound == f"{module}.{rest[0]}":
        return qualified
    return ".".join([bound, *rest[1:]])


def split_module(qualified: str, program: Program) -> tuple[str, list[str]]:
    """The longest prefix that is a module under the root, and the names after it."""
    parts = qualified.split(".")
    for size in range(len(parts), 0, -1):
        name = ".".join(parts[:size])
        if name in program.paths:
            return (name, parts[size:])
    return ("", parts)
