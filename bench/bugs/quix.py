"""QuixBugs: classic algorithms, each with a bug on one line, and the assertions that do not notice it."""
import ast
import builtins
import json

import dataset

URL = f"{dataset.HUB}/Muennighoff/quixbugs/resolve/b09caa99f5727caa2849880799292685fd722f99"
FILES = ("quixbugs_python.jsonl",)


def problems(folder):
    return [json.loads(line) for line in (folder / FILES[0]).read_text().splitlines()]


def case(problem):
    tree = ast.parse(problem["tests"]).body
    asserts = [node for node in tree if isinstance(node, ast.Assert)]
    if len(asserts) < len(tree):
        return None  # the few with a hand-written graph as input
    tests, name = [ast.unparse(node) for node in asserts], problem["name"]
    parts = {"outside": [], "parameter": name, "setup": [], "asserts": tests}
    right = {kind: [dataset.in_process(dataset._passes, problem[kind], parts, name, number) is True for number in range(len(tests))] for kind in ("buggy_program", "solution")}
    blind = [test for test, passed in zip(tests, right["buggy_program"]) if passed]
    if not all(right["solution"]) or not blind or len(blind) == len(tests):
        return None
    return {"task": name, "wrong": problem["buggy_program"].rstrip() + "\n", "good": problem["solution"].rstrip() + "\n", "every": tests, "blind": blind}


def test_file(tests):
    names = sorted({node.func.id for test in tests for node in ast.walk(ast.parse(test)) if isinstance(node, ast.Call) and isinstance(node.func, ast.Name)} - set(dir(builtins)))
    return f"from src.solution import {', '.join(names)}\n" + "".join(f"\n\ndef test_{number}():\n    {test}\n" for number, test in enumerate(tests, 1))
