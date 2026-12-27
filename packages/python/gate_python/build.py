"""Builds the Program: parsed modules, symbol tables, field types and local types."""

from dataclasses import dataclass, replace
from itertools import chain

from gate_python import bindings, environment, fields, lexing, parsing, symbols
from gate_python.model import ClassInfo, Config, FunctionInfo, Module, Problem, Program, SourceFile


@dataclass(frozen=True)
class Built:
    program: Program
    problems: tuple[Problem, ...]


def build(sources: tuple[SourceFile, ...], config: Config, edited: frozenset[str] = frozenset()) -> Built:
    """The whole program. When only the edited files are asked about, the others are read for what they define."""
    wanted = [source for source in sources if not parsing.is_generated(source, config)]
    parsed = [parsing.module_of(source, config, _tokenizer(source.path, edited)) for source in wanted]
    modules = [module for module in parsed if isinstance(module, Module)]
    problems = tuple(problem for problem in parsed if isinstance(problem, Problem))
    return Built(_typed(_tables(modules)), problems)


def _tokenizer(path: str, edited: frozenset[str]) -> parsing.Tokenizer:
    return lexing.tokens_of if not edited or path in edited else parsing.without_tokens


def _tables(modules: list[Module]) -> Program:
    tables = bindings.all_bindings(modules)
    declared = list(chain.from_iterable(_declarations(module, tables[module.path]) for module in modules))
    functions = [item for item in declared if isinstance(item, FunctionInfo)]
    classes = [item for item in declared if isinstance(item, ClassInfo)]
    return Program(
        modules={module.path: module for module in modules},
        paths={module.name: module.path for module in modules},
        namespaces=frozenset(chain.from_iterable(_prefixes(module.name) for module in modules)),
        bindings=tables,
        functions={function.qualified: function for function in reversed(functions)},
        all_functions=tuple(functions),
        classes={info.qualified: info for info in reversed(classes)},
        fields={},
        envs={},
    )


def _declarations(module: Module, table: dict[str, str]) -> list[FunctionInfo | ClassInfo]:
    return symbols.declarations(module.tree, symbols.Place(module, table, module.name, ""))


def _prefixes(name: str) -> list[str]:
    parts = name.split(".")
    return [".".join(parts[:size]) for size in range(1, len(parts) + 1)]


def _typed(program: Program) -> Program:
    with_fields = replace(program, fields=fields.field_types(program))
    return replace(with_fields, envs=environment.environments(with_fields))
