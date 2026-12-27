"""Real wrong submissions to programming contests, each with a correct one and the official tests that do not notice the bug."""
import difflib
import io
import resource
import sys

import dataset

URL = f"{dataset.HUB}/deepmind/code_contests/resolve/802411c3010cb00d1b05bad57ca77365a3c699d6/data"
FILES = ("test-00000-of-00001-9c49eeff30aacaa8.parquet", "valid-00000-of-00001-5e672c5751f060d3.parquet")
PYTHON3 = 3
TESTS = 10
LONGEST = 1000
CANDIDATES = 15
PAIRS = 10
MEMORY = 1 << 30
HEAD = '''import io
import runpy
import sys


def run(text, monkeypatch, capsys):
    monkeypatch.setattr(sys, "stdin", io.TextIOWrapper(io.BytesIO(text.encode())))
    runpy.run_module("src.solution", run_name="__main__")
    return capsys.readouterr().out.split()
'''


def problems(folder):
    import pyarrow.parquet
    return [row for name in FILES for row in pyarrow.parquet.read_table(folder / name).to_pylist()]


def _codes(problem, kind):
    found = [code for language, code in zip(problem[kind]["language"], problem[kind]["solution"]) if language == PYTHON3]
    return list(dict.fromkeys(found))[:CANDIDATES]


def _tests(problem):
    """The official tests: the examples first, then the hidden ones, then the generated ones."""
    pairs = [pair for kind in ("public_tests", "private_tests", "generated_tests") for pair in zip(problem[kind]["input"], problem[kind]["output"])]
    return [pair for pair in dict.fromkeys(pairs) if len(pair[0]) <= LONGEST]


def _outcomes(code, texts):
    """For each input: the words the program prints, or None when it fails."""
    resource.setrlimit(resource.RLIMIT_AS, (MEMORY, MEMORY))
    program, found = compile(code, "solution.py", "exec"), []
    for text in texts:
        sys.stdin, sys.stdout = io.TextIOWrapper(io.BytesIO(text.encode())), io.TextIOWrapper(io.BytesIO())
        try:
            exec(program, {"__name__": "__main__"})
        except SystemExit:
            pass
        except Exception:
            found.append(None)
            continue
        sys.stdout.flush()
        found.append(sys.stdout.buffer.getvalue().decode().split())
    return found


def _right(code, tests):
    """Which tests the program passes; None when it does not finish, because slow is not the same as wrong."""
    found = dataset.in_process(_outcomes, code, [text for text, _ in tests])
    return [words == wanted.split() for words, (_, wanted) in zip(found, tests)] if isinstance(found, list) else None


def case(problem):
    """The most similar wrong and correct program, with the first tests, and one that notices the bug if none of those does."""
    tests = _tests(problem)
    pairs = [(wrong, good) for wrong in _codes(problem, "incorrect_solutions") for good in _codes(problem, "solutions")]
    alike = sorted(pairs, key=lambda pair: -difflib.SequenceMatcher(None, *(code.split() for code in pair), autojunk=False).ratio())
    for wrong, good in alike[:PAIRS]:
        found, reference = _right(wrong, tests), _right(good, tests)
        if found is None or reference is None or not all(reference) or all(found):
            continue
        every = sorted({*range(min(TESTS, len(tests))), found.index(False)})
        blind = [number for number in every if found[number]]
        if blind:
            return {"task": problem["name"], "wrong": _module(wrong), "good": _module(good), "every": [tests[n] for n in every], "blind": [tests[n] for n in blind]}
    return None


def _module(code):
    return code.replace("\r\n", "\n").rstrip() + "\n"


def test_file(tests):
    return HEAD + "".join(f"\n\ndef test_{number}(monkeypatch, capsys):\n    assert run({text!r}, monkeypatch, capsys) == {wanted.split()!r}\n" for number, (text, wanted) in enumerate(tests, 1))
