"""The cases: human-written bugs from HumanEvalPack, each with the original tests that do not notice it."""
import ast
import hashlib
import json
import multiprocessing
import urllib.request
from pathlib import Path

HUB = "https://huggingface.co/datasets"
SOURCES = {
    "humanevalpack.parquet": (f"{HUB}/bigcode/humanevalpack/resolve/9a41762f73a8cb23bb5811b73d5aab164efcf378/python/test-00000-of-00001.parquet", None),
    "humanevalplus.jsonl": (f"{HUB}/evalplus/humanevalplus/resolve/d32357cf319e50e9c8d8dab5ea876c72b0fd321b/test.jsonl", None),
}
SECONDS = 5


def download(folder):
    folder.mkdir(parents=True, exist_ok=True)
    for name, (url, _) in SOURCES.items():
        if not (folder / name).exists():
            urllib.request.urlretrieve(url, folder / name)
    return {name: hashlib.sha256((folder / name).read_bytes()).hexdigest() for name in SOURCES}


def tasks(folder):
    import pyarrow.parquet
    return pyarrow.parquet.read_table(folder / "humanevalpack.parquet").to_pylist()


def extra_inputs(folder):
    """HumanEval+: many more inputs per task, by entry point."""
    found = {}
    for line in (folder / "humanevalplus.jsonl").read_text().splitlines():
        row = json.loads(line)
        for node in ast.walk(ast.parse(row["test"])):
            if isinstance(node, ast.Assign) and getattr(node.targets[0], "id", "") == "inputs":
                try:
                    found[row["entry_point"]] = ast.literal_eval(node.value)
                except ValueError:
                    pass
    return found


def source(task, body):
    """The module. The prompt may define helpers before the function, so it is kept, docstrings and all."""
    return f"{task['import']}\n{task['prompt'].rstrip()}\n{task[body].rstrip()}\n".lstrip()


def suite(task):
    """The original tests as (setup, statements that assert). `assert True` proves nothing and is left out."""
    tree = ast.parse(f"{task['test_setup']}\n{task['test']}")
    check = next(node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name == "check")
    outside = [node for node in tree.body if node is not check and not _calls_check(node)]
    parameter = check.args.args[0].arg
    setup, asserting = [], []
    for node in check.body:
        asserts = [part for part in ast.walk(node) if isinstance(part, ast.Assert)]
        if not asserts:
            setup.append(node)
        elif not all(isinstance(part.test, ast.Constant) for part in asserts):
            asserting.append(node)
    return {"outside": [ast.unparse(node) for node in outside], "parameter": parameter,
            "setup": [ast.unparse(node) for node in setup if not isinstance(node, ast.Pass)], "asserts": [ast.unparse(node) for node in asserting]}


def _calls_check(node):
    return isinstance(node, ast.Expr) and isinstance(node.value, ast.Call) and getattr(node.value.func, "id", "") == "check"


def test_file(task, parts, keep):
    name = task["entry_point"]
    alias = [] if parts["parameter"] == name else [f"{parts['parameter']} = {name}"]
    blocks = [f"from src.solution import *\nfrom src.solution import {name}", *parts["outside"], *alias]
    for number in keep:
        body = "\n".join([*parts["setup"], parts["asserts"][number]])
        blocks.append(f"\ndef test_{number + 1}():\n" + "\n".join("    " + line for line in body.splitlines()))
    return "\n".join(blocks) + "\n"


def in_process(function, *arguments, seconds=SECONDS):
    """The result of the function, or None when it does not finish in time."""
    context = multiprocessing.get_context("fork")
    receiver, sender = context.Pipe(False)
    process = context.Process(target=_send, args=(sender, function, arguments))
    process.start()
    result = receiver.recv() if receiver.poll(seconds) else None
    process.kill()
    process.join()
    return result


def _send(sender, function, arguments):
    try:
        sender.send(function(*arguments))
    except BaseException as error:  # the code under test may do anything
        sender.send(("raised", type(error).__name__))


def _passes(code, parts, name, number):
    space = {}
    exec(code, space)
    exec("\n".join([*parts["outside"], f"{parts['parameter']} = {name}", *parts["setup"], parts["asserts"][number]]), space)
    return True


def passing(task, body, parts):
    """The numbers of the original assertions that this version of the code passes."""
    code = source(task, body)
    return [number for number in range(len(parts["asserts"])) if in_process(_passes, code, parts, task["entry_point"], number) is True]
