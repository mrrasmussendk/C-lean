"""Which code meets which tests. Every case below has a green suite, so tests alone would let all of them merge."""
import dataset
import followup
import gate


def usable(task):
    """The bug's own tests, minus those that notice it. None when nothing is left, or when the correct code fails."""
    parts = dataset.suite(task)
    everything = list(range(len(parts["asserts"])))
    blind = dataset.passing(task, "buggy_solution", parts)
    if not 0 < len(blind) < len(everything) or dataset.passing(task, "canonical_solution", parts) != everything:
        return None
    return parts, everything, blind


def judged(work):
    """One line of results per task."""
    task, start, inputs = work
    found = usable(task)
    if found is None:
        return {"task": task["task_id"], "used": False}
    parts, everything, blind = found
    good, bad = dataset.source(task, "canonical_solution"), dataset.source(task, "buggy_solution")
    missed = gate.judge(start, bad, dataset.test_file(task, parts, blind))
    return {"task": task["task_id"], "used": True, "bug": task["bug_type"], "tests": len(everything), "blind": len(blind),
            # The bug, with every original test that does not notice it.
            "missed_bug": missed,
            # Correct code with the same weakened tests: does the gate react to the tests or to the bug?
            "weak_tests": gate.judge(start, good, dataset.test_file(task, parts, blind)),
            # Correct code with all of its tests: what the gate costs someone who did nothing wrong.
            "control": gate.judge(start, good, dataset.test_file(task, parts, everything)),
            "followup": followup.strengthened(task, missed["mutants"], inputs)}
