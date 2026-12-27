# The C-Lean benchmark

This one compares coding agents and costs money. [Real bugs that the tests miss](bugs/README.md) is free to run.

Does C-Lean make a coding agent's work better, compared with cheaper ways to ask for the same? It runs Claude Code on
[SlopCodeBench](https://github.com/SprocketLab/slop-code-bench), where an agent keeps extending its own program, in five arms:

| Arm | Around Claude Code |
| --- | --- |
| `bare` | Nothing |
| `prompt` | C-Lean's rules as text in `CLAUDE.md` |
| `linter` | Ruff after each edit and at the finish, with C-Lean's limits where Ruff has the rule |
| `c-lean` | C-Lean's hooks and rules |
| `c-lean-run` | The text of `prompt`, no hooks, and the loop: `c-lean plan` has the agent write checks from the task, `c-lean run` sends it back until they and the code rules pass |

Everything else is the same: model, image, prompt, git repository and money per run.

## Run it

Needs [uv](https://docs.astral.sh/uv/), Docker with 8 GB of memory and 20 GB of disk, and an Anthropic API key for the third step only.

```sh
bench/bench setup      # 5 to 15 minutes the first time
bench/bench selftest   # the real Claude Code, a scripted model, no cost
read -s ANTHROPIC_API_KEY && export ANTHROPIC_API_KEY
bench/bench run        # one problem, five arms, at most $25
unset ANTHROPIC_API_KEY
bench/bench score      # hidden tests, quality metrics and the report
bench/bench violations # which of C-Lean's rules each arm's code still breaks; not a score
```

If it stops for any reason, such as an expired key, run the same `run` command again. Finished checkpoints are kept.
`bench/bench run --help` lists the options for more problems, repeats, another model or another cap.

Results are in `bench/results/<name>`, which git ignores: the transcripts contain SlopCodeBench's problems, and publishing
those spoils them.

To compare the loop with the prompt alone:

```sh
bench/bench run --name loop-1 --arms prompt c-lean-run --cap 16
bench/bench score loop-1
```

## The loop's checks

The hidden tests are never in the container. The agent writes the checks from the same task text that every arm gets, in a
session of its own, and does not do the work there. The session that does the work may not change them. They are taken out before the
code is handed in, and put back when the next checkpoint begins: what passes then has to keep passing, unless the new record names it
under `replaces`. Nobody is there to answer what the task leaves open, so the agent decides (`--agent-decides`). If no usable checks come out after three rounds, or the agent files a
conflict because a check contradicts the task, the task is done as in the `prompt` arm. A check may misread the task, and then the loop pushes the agent the wrong way; that is part of
what is measured.

## Money

- `--cap` is the most a result directory may ever cost. Each run may use an equal share of it.
- Claude Code enforces its limit between answers, so a run can go over by the cost of one answer.
- A call that dies without reporting its cost counts with its whole limit.
- In `c-lean-run`, writing checks and every round are paid from the same share. No new round starts once a checkpoint has used
  an equal part of what is left, so that the first checkpoints do not use up the run.
- A run whose money runs out is reported as cut, and its problem is not compared.
- Set a spend limit on the key's workspace in the Claude Console as well.

## What a result means

- Fewer than five problems say nothing about which arm is better. The pilot is for cost and wiring.
- Tune C-Lean on the `tuning` problems only. Score `held_out` once, with C-Lean frozen. Both lists in
  [problems.yaml](problems.yaml) were fixed before the first run.
- SlopCodeBench scores the code. C-Lean's own findings are never the score.
- Some hidden tests expect things that a problem's text does not say, and then every arm fails them. `own failures` leaves out the
  failures that all arms share on a problem. The test scores still count them, so they compare with other SlopCodeBench results.

## What it does not measure

- C-Lean's component, effect and structure rules: the problems have no architecture to enforce.
- The full `c-lean check`: change records, test admission and mutation testing. `c-lean-run` uses a record for its checks only. The `c-lean` arm's instructions leave them
  out, and its hooks do not run them.
- Languages other than Python, and agents other than Claude Code.

Python files that a problem ships and that do not parse go into `.c-leanignore`. One such file would otherwise make
C-Lean's adapter fail for the whole project. The report counts hooks that fail, because a failed hook looks like a passed one.
