"""
What happens when somebody does what the gate asks: adds a test for each surviving mutant until none is left.

The added tests take their inputs from HumanEval+ and their expected values from the correct solution. An input is chosen only
because a surviving mutant of the code under test answers it differently, never because the bug does. The comparison adds as
many tests with inputs drawn at random from the same pool.
"""
import copy
import random

import dataset

DRAWS = 200
POOL = 300


def strengthened(task, rows, inputs):
    """None when HumanEval+ has no readable inputs for the task."""
    if not inputs:
        return None
    pool = inputs[:POOL]
    name, code = task["entry_point"], dataset.source(task, "buggy_solution")
    right, wrong = (_answers(dataset.source(task, body), name, pool) for body in ("canonical_solution", "buggy_solution"))
    if right is None or wrong is None:
        return None
    reveals = [mine != other for mine, other in zip(right, wrong)]
    chosen, left = [], 0
    survivors = [_built(code, row) for row in rows if row["status"] == "Survived" and not row["context"]]
    for mutant in survivors:
        answers = _answers(mutant, name, pool)
        kills = [number for number in range(len(pool)) if answers is None or answers[number] != wrong[number]]
        if not kills:
            left += 1
        elif not set(kills) & set(chosen):
            chosen.append(kills[0])
    draw = random.Random(task["task_id"])
    drawn = [any(reveals[number] for number in draw.sample(range(len(pool)), len(chosen))) for _ in range(DRAWS)]
    return {"survivors": len(survivors), "unkillable": left, "added": len(chosen), "pool": len(pool), "revealing": sum(reveals),
            "caught": any(reveals[number] for number in chosen), "caught_at_random": sum(drawn) / DRAWS}


def _built(code, row):
    data = code.encode()
    return (data[: row["start"]] + row["replacement"].encode() + data[row["end"] :]).decode()


def _answers(code, name, pool):
    """The printed answer to each input, or None when the code does not get through them in time."""
    found = dataset.in_process(_answer_all, code, name, pool)
    return found if isinstance(found, list) else None


def _answer_all(code, name, pool):
    space = {}
    exec(code, space)
    return [_answer(space[name], arguments) for arguments in pool]


def _answer(function, arguments):
    try:
        result = function(*copy.deepcopy(arguments))
        return repr(round(result, 6) if isinstance(result, float) else result)
    except Exception as error:
        return f"raises {type(error).__name__}"
