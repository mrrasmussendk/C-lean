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

The figures below count the **test check**: a small change to the code that no test notices (`C4.survivor`), or a changed line that no test
reaches (`C4.uncovered`).

## Results

The source after 0.9.0, 2026-12-27. Shares have a 95% Wilson interval.

| Stops the change | Bug, tests miss it | Correct code, same weakened tests | Correct code, all its tests |
| --- | --- | --- | --- |
| Green tests | 0 of 122, by construction | 0 | 0 |
| 100% line and branch coverage | 54 (44%, 36–53%) | 54 (44%) | 8 (7%, 3–12%) |
| C-Lean 0.9.0, test check | 65 (53%, 44–62%) | 73 (60%) | 35 (29%, 21–37%) |
| **C-Lean now, test check** | **82 (67%, 58–75%)** | 87 (71%) | 35 (29%, 21–37%) |
| C-Lean 0.9.0, all rules | 97 (80%, 71–86%) | 99 (81%) | 86 (70%, 62–78%) |
| C-Lean now, all rules | 92 (75%, 67–82%) | 92 (75%) | 49 (40%, 32–49%) |
| C-Lean now, thorough mutants, test check | 114 (93%, 88–97%) | 117 (96%) | 63 (52%, 43–60%) |
| C-Lean now, thorough mutants, all rules | 116 (95%, 90–98%) | 119 (98%) | 74 (61%, 52–69%) |

The first run showed that 0.9.0 only reported changed lines that no test reaches. They block now in a repository
set up with `c-lean init`. `DC03`, the rule on unnamed numbers, stopped 60 correct solutions and is a report now. We changed both after seeing
these cases, so the gain is measured on the same data that suggested it. "All rules" now is the last full run with the `DC03` findings left out.

The thorough rows are for `tests.mutants: thorough`, which is off by default: `bench/bugs/run --thorough`.

- **Thorough mutants find more weak tests and stop more correct code.** They stop 24 more bugs than the default and 25 more correct solutions.
  With full line and branch coverage they stop 60 of 68 bugs. The tests they ask for reveal the bug in 76 of 111 cases, against 43 by default
  and 48 for as many random tests. A check takes 5.5 s instead of 4.1 s in the median. We chose these mutants while looking at the bugs that
  got through here, so expect less than 95% on other code.
- **It finds what coverage cannot.** In 68 cases the tests cover every line and branch and still miss the bug. The test check stops 31 of them
  (46%, 34–57%).
- **The tests it asks for find the bug.** We added a test for each surviving mutant, with inputs from
  [HumanEval+](https://huggingface.co/datasets/evalplus/humanevalplus) and answers from the correct code. Where such a test existed, it
  revealed the bug in 43 of 46 cases (93%, 82–98%). As many random tests from the same inputs did so in 56%.
  Counted over all 111 cases with extra inputs, that is 39% against 23%.
- **It judges the tests, not the bug.** Correct code with the same weakened tests is stopped about as often.
- **It also stops correct code with its full tests**, in 35 cases. In 10 of those, an extra input showed a real gap in the tests. In 23 none of up
  to 300 inputs did, so the mutant probably behaves like the code and a person has to waive it. For 2 there were no inputs.
- **Do not quote the 75%.** The style rules also stop correct code that was not written to them. After the test check, `GR01`, which asks for
  type annotations, stops the most: 18 of the 122 correct solutions.

## What it does not show

- The functions are short and are commonly used to test models. Larger code may behave differently.
- Taking assertions away imitates a weak test suite. It is not a sample of what agents write.
- The follow-up is one round, and its author knows the right answers. An agent may not.

## Speed

`c-lean check --file` on up to 20 files per package, chosen at random with a fixed seed. Python adapter, 4 cores of a 2.6 GHz Xeon in a cloud container.

| Package | Python files | Lines, without blank ones | 0.9.0, median | Now, median | Now, slowest |
| --- | --- | --- | --- | --- | --- |
| Flask 3.1.0 | 24 | 7,342 | 0.7 s | 0.5 s | 0.7 s |
| Click 8.1.8 | 16 | 8,260 | 1.0 s | 0.7 s | 1.1 s |
| Rich 13.9.4 | 78 | 23,409 | 2.3 s | 0.9 s | 1.1 s |
| Django 5.1.4 | 879 | 134,077 | 13.2 s | 4.0 s | 7.4 s |

0.9.0 is the released program, "now" is a build from source. The check still parses the whole project, because a name can be defined or used
anywhere, so the wait grows with the project. In Django, `c-lean init` drafted one component only, because the JavaScript adapter was not installed.
