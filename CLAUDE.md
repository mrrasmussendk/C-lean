# C-Lean

A merge gate for changes written by coding agents. Start with `README.md`; `docs/architecture.md` explains the design.

## Layout

- `core/`: the CLI and every merge decision (C#, .NET 10). Side effects stay in `Effects` and `Collect`.
- `packages/<language>/`: the analyzers. JavaScript shares the TypeScript build.
- `spec/`: the rules and the adapter protocol. `corpus/`: expected results that every analyzer must match.
- `harness/`: runs the corpus. `tools/`: checks and packaging.

Each part has its own `gate.yaml` and `architecture.yaml`. There is none at the root, so `c-lean check` does not run there.

## Check your work

```sh
tools/check                      # fast checks of what changed; also runs when Claude Code finishes
tools/selfhost core              # one part against its own rules
harness/bin/gate-corpus python   # corpus for core, csharp, typescript, javascript or python
python3 -m unittest discover -s core/checks -p 'check_*.py'   # core behaviour, about a minute
tools/self-gate core             # full merge decision on committed changes
```

You need .NET 10, Python 3.13+ with PyYAML, and Node 22+ for TypeScript and JavaScript.
`.github/workflows/gate.yml` lists everything CI runs.

## Rules for changes

- Changing what a rule means takes the spec, the implementation and the corpus together.
- Fix a finding in the code. Do not weaken `gate.yaml`, `architecture.yaml` or a corpus expectation to make a check pass.
- `install.sh` and `action.yml` run on users' machines, and installed copies update from the latest release. Keep them backward compatible.
- After changing an action in a workflow, run `gh actions-lock` and commit `.github/workflows/actions.lock`. The lockfile
  does not cover `action.yml`; pin actions there to a full commit SHA with the version in a comment.
- Update `docs/` when a command, option or setting changes.
