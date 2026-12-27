# Real bugs that the tests miss

Tests are green, and the code is wrong. Does C-Lean stop it? No model and no API key are involved, and anyone can run it again:

```sh
bench/bugs/run          # about 366 full checks; needs uv, git and an installed c-lean
bench/bugs/run speed    # the check after an edit, on real packages; run it on an idle machine
```

## Method

[HumanEvalPack](https://huggingface.co/datasets/bigcode/humanevalpack) has 164 Python tasks, each with correct code, tests, and a bug
written by a person. Per task we take away the assertions that notice the bug and keep all others. 122 tasks can be used. In the other 42,
every assertion notices the bug. Each case is a commit in a fresh repository, set up with `c-lean init` and its defaults.

The figures below count the **test check** (`C4.survivor`): a small change to the code that no test notices.

## Results

C-Lean 0.9.0, 2026-12-27. Shares have a 95% Wilson interval.

| Stops the change | Bug, tests miss it | Correct code, same weakened tests | Correct code, all its tests |
| --- | --- | --- | --- |
| Green tests | 0 of 122, by construction | 0 | 0 |
| 100% line and branch coverage | 54 (44%, 36–53%) | 54 (44%) | 8 (7%, 3–12%) |
| **C-Lean, test check** | **65 (53%, 44–62%)** | 73 (60%) | 35 (29%, 21–37%) |
| Either of the two | 81 (66%) | 87 (71%) | 37 (30%) |
| C-Lean, all rules | 97 (80%, 71–86%) | 99 (81%) | 86 (70%, 62–78%) |

- **It finds what coverage cannot.** In 68 cases the tests cover every line and branch and still miss the bug. The test check stops 27 of them
  (40%, 29–52%).
- **The tests it asks for find the bug.** We added a test for each surviving mutant, with inputs from
  [HumanEval+](https://huggingface.co/datasets/evalplus/humanevalplus) and answers from the correct code. Where such a test existed, it
  revealed the bug in 43 of 46 cases (93%, 82–98%). As many random tests from the same inputs did so in 56%.
  Counted over all 111 cases with extra inputs, that is 39% against 23%.
- **It judges the tests, not the bug.** Correct code with the same weakened tests is stopped about as often.
- **It also stops correct code with its full tests**, in 35 cases. In 10 of those, an extra input showed a real gap in the tests. In 23 none of up
  to 300 inputs did, so the mutant probably behaves like the code and a person has to waive it. For 2 there were no inputs.
- **Do not quote the 80%.** The style rules stop correct code almost as often: this code was not written to them. `DC03` stopped 60 of the
  122 correct solutions and `GR01` 18.

## What it does not show

- The functions are short and are commonly used to test models. Larger code may behave differently.
- Taking assertions away imitates a weak test suite. It is not a sample of what agents write.
- The follow-up is one round, and its author knows the right answers. An agent may not.
- Only survivors block. Lines that no test reaches are reported (`C4.uncovered`), and those are most of what coverage stops and C-Lean does not.

## Speed

`c-lean check --file` on up to 20 files per package, chosen at random with a fixed seed. Python adapter, 4 cores of a 2.6 GHz Xeon in a cloud container.

| Package | Python files | Lines, without blank ones | Median | Slowest |
| --- | --- | --- | --- | --- |
| Flask 3.1.0 | 24 | 7,342 | 0.7 s | 0.9 s |
| Click 8.1.8 | 16 | 8,260 | 1.0 s | 1.7 s |
| Rich 13.9.4 | 78 | 23,409 | 2.3 s | 2.8 s |
| Django 5.1.4 | 879 | 134,077 | 13.2 s | 18.9 s |

The check reads the whole project to judge one file, so the wait grows with the project. In Django, `c-lean init` drafted one component only,
because the JavaScript adapter was not installed there.
