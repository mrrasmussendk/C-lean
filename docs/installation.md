# Installation

```mermaid
flowchart LR
    Release[Download verified standalone CLI] --> Project{Project language}
    Project -->|Python| Python[Python and PyYAML]
    Project -->|JavaScript or TypeScript| Node[Node and npm]
    Project -->|C sharp| SDK[.NET SDK]
    Python --> Run[Run c-lean]
    Node --> Run
    SDK --> Run
```

[Back to the overview](../README.md) · [CLI reference](cli.md)

## Install for your project language

The installed CLI is a standalone native executable. **Python projects do not need
.NET or Node.** The .NET SDK is needed only to develop/build the core itself or to use
the C# adapter.

```sh
curl -fsSL https://raw.githubusercontent.com/mrrasmussendk/C-lean/main/install.sh \
  | GATE_LANGUAGES=python sh
```

From a clone, use `GATE_LANGUAGES=python ./install.sh`. This downloads the same prebuilt
release; it does not compile the core or download an SDK. Downloads become available
when a standalone release has been published. Until then, or for a private/offline
installation, use a verified local release archive as described below. An unavailable
release fails with an explanation; the installer never falls back to downloading .NET.

| Project | Select adapters | Runtime prerequisites |
| --- | --- | --- |
| Python | `GATE_LANGUAGES=python` | Python 3.13+; PyYAML is installed in an isolated environment if missing |
| JavaScript | `GATE_LANGUAGES=javascript` | Node 22+ and npm |
| TypeScript | `GATE_LANGUAGES=typescript` | Node 22+ and npm |
| C# | `GATE_LANGUAGES=csharp` | .NET 10 SDK |
| External adapter or core-only commands | `GATE_LANGUAGES=none` | No language toolchain for the CLI itself; install external adapters separately |
| Mixed | `GATE_LANGUAGES=python,typescript` | Only the selected languages' prerequisites |

Without `GATE_LANGUAGES`, the installer selects adapters whose toolchain commands are
present. Explicit selection avoids building unrelated adapters on a development machine.
Git is needed for normal repository checks, but not to download the prebuilt release.
The Python adapter uses an isolated environment when PyYAML is missing; the installer
does not change externally managed Python packages or use `--break-system-packages`.

Release targets are Linux and macOS, each on x64 and arm64. Linux release builds use
Ubuntu 24.04/glibc; use a compatible distribution (not Alpine/musl). macOS release
builds are tested on macOS 15. On Windows use WSL with the matching Linux release.

| Setting | Default | Purpose |
| --- | --- | --- |
| `GATE_LANGUAGES` | Detect installed toolchains | Comma- or space-separated `python`, `javascript`, `typescript`, `csharp`; `none` installs only the core |
| `GATE_VERSION` | `latest` | Published release tag, such as `v0.1.0`; branches are not release assets |
| `GATE_AUTO_UPDATE` | `1` | Set to `0` during installation or in your shell to disable automatic updates |
| `GATE_HOME` | `~/.gate` | Stores complete installations under `releases/` |
| `GATE_BIN` | `~/.local/bin` | Installs command launchers; add this directory to `PATH` |
| `GATE_ARCHIVE` | Download from GitHub Releases | Local archive with an adjacent `.sha256` file |
| `GATE_RELEASE_URL` | This repository's GitHub Releases URL | Release mirror with the same asset layout |

`GATE_REF` is a compatibility alias for `GATE_VERSION` when the latter is unset; it now
names a release tag, not a branch. `GATE_DOTNET` and `GATE_REPO` are no longer used: no
SDK bootstrap or source clone occurs. Existing source checkouts are never reset.

Archives and their SHA-256 files are verified before extraction. Preparation and adapter
validation finish before command launchers are replaced. Older installation directories
remain available under `GATE_HOME/releases`; remove unused ones when no launcher refers
to them. The legacy `gate` command remains an alias for `c-lean`.

### JavaScript

Select `GATE_LANGUAGES=javascript` for a release that includes the JavaScript
adapter. For a mixed project use `GATE_LANGUAGES=javascript,typescript`. The two
launchers share one build and use separate language keys in `gate.yaml`.

To try the current checkout directly, run these commands from the C-Lean root.

```sh
dotnet build core -c Release
(cd packages/typescript && npm ci && npm run build)
core/bin/gate init --root /path/to/project
```

`init` detects `.js`, `.jsx`, `.mjs` and `.cjs` files. For an existing configuration,
add `javascript` to `languages`, include JavaScript tests in `paths.tests` and
select the adapter in your workflow. `init` sets the test command of a new
configuration; for an existing one, merge the relevant settings below into `gate.yaml`.

```yaml
languages: [javascript]
paths:
  tests: ["**/tests/**", "**/test/**", "**/__tests__/**", "**/*.test.js", "**/*.spec.js"]
tests:
  commands:
    javascript: 'node --test --test-reporter=junit --test-reporter-destination="$GATE_JUNIT" ${GATE_TEST_FILES:-tests/*.test.js}'
```

The adapter works without compiler configuration. It reads `jsconfig.json` or
falls back to `tsconfig.json` for module resolution. It uses inference and JSDoc
for type-sensitive rules. A project's test runner must support any JSX it runs.
See [project test commands](workflow.md#project-test-commands) for setup and test selection.

### Automatic updates

Standalone installations tracking `latest` check for a newer stable release in the
background on the first regular command each UTC day, starting the day after installation.
The running command keeps its version and output. Once the download passes SHA-256,
platform, version and adapter checks, subsequent commands use the new release.
If a check or installation fails, the current version stays active and the next
automatic attempt is the following day. Run a manual update to retry sooner and see errors.

```sh
c-lean version         # Show the installed version.
c-lean update --check  # Check availability without installing.
c-lean update          # Install a newer stable version now.
```

Updates use the original release mirror and selected adapters. Keep their toolchains
available. Set `GATE_AUTO_UPDATE=0` when installing to keep updates manual, or export
it in your shell to pause automatic checks. Automatic checks skip CI, offline commands,
hooks, help and version queries. Plain HTTP mirrors only support manual updates.

Pinned versions, local archives, source checkouts and .NET tool installs stay under
your control. To switch to automatic updates, or to upgrade an installation that
predates the updater, run the current installer once with `GATE_VERSION=latest`,
your chosen `GATE_LANGUAGES` and no `GATE_ARCHIVE`. Use a release that includes the updater.
`GATE_HOME/current` records the active release directory.

### Update a repository to the release after 0.9.0

Nothing gets stricter or looser by itself. `c-lean init` writes two new defaults for new repositories; an existing `gate.yaml` keeps
what it says. To take them over, set them yourself:

```yaml
rules:
  DC03: {severity: report}  # unnamed numbers no longer need an acknowledgement
tests:
  uncovered: block          # a changed line that no test reaches stops the change
```

The line is in the findings as `C4.uncovered`. Add a test, delete the line, or let a human
[waive it](workflow.md#project-test-commands).

### Update a repository to 0.9.0

Run `c-lean init` in each repository. It adds two hooks to `.claude/settings.json` that run the tests and mutants of
each commit [in the background](workflow.md#agent-hooks). `hooks.ahead: false` in `gate.yaml` turns them off. It also
[finds your test command](workflow.md#how-init-finds-your-tests) if `tests.commands` is still `{}`.

`c-lean check` asks more of the tests. Besides
operators, it now also makes conditions false, removes calls and empties returned values on the changed
lines. Expect more mutants per change, a longer mutation run and more `C4.survivor` findings. Add a test,
[accept a mutant no test can kill](workflow.md#project-test-commands), or ignore a kind of mutant in
`.gate/mutation-ignore.yaml`.

`c-lean check` also behaves differently:

1. The test runtime budget is gone. `C4.budget` no longer appears, and
   `tests.runtime_budget_seconds` in `gate.yaml` has no effect. You can delete it.
2. A mutant stops at the first test that kills it. A check no longer reports new tests without
   a unique kill (`C4.redundant`) unless `tests.redundancy` is `warn` or `block`. Use
   `c-lean tests nightly` and `c-lean tests prune` to look for them.

### Update a repository to 0.8.0

No files in your repositories need to change. `c-lean check` behaves differently. The first
two points already apply to v0.7.0:

1. A change that something else already blocks is reported without running its mutants.
   They run once that is resolved. Pass `--keep-going` to run them at once; see
   [what the mutation run costs](workflow.md#what-the-mutation-run-costs).
2. `killedBy` can list fewer tests, because a mutant stops once the result is settled.
   If you read the full kill matrix from a check, use `c-lean tests nightly` instead.
3. With `tests.isolated_files`, only test files that can detect a mutant run for it. These
   files must give the same result on every run.

### Update a repository to 0.6.0

In each repository set up with an earlier version:

1. Run `c-lean init`. It adds the `PreToolUse` and `SessionStart` hooks to
   `.claude/settings.json` and refreshes the generated instructions.
2. For OpenCode, delete `.opencode/plugins/c-lean.js` before that, so `init` writes the
   new plugin, which also checks the work when the agent finishes. An existing file is kept.
3. Expect a finishing agent to be sent back up to five times instead of once. Set
   `hooks.finish_attempts` in `gate.yaml` to change it; see [agent hooks](workflow.md#agent-hooks).
4. If `architecture.yaml` does not describe the structure you want, correct it: a finishing
   agent is now also sent back for new forbidden dependencies and misplaced files.

### Update a repository to 0.5.0

`c-lean update` replaces the tool, not the files in your repositories. In each
repository set up with an earlier version:

1. Run `c-lean init`. It adds the missing hooks to `.claude/settings.json`, keeps your
   other settings, and refreshes the generated instructions. If it warns that the hooks
   were not added, copy the printed ones in yourself.
2. Run `c-lean doctor`. Add the agent files it names to `protected` in `gate.yaml`.
3. Add your agent's commit name or address to `implementers`. Claude Code signs with
   `noreply@anthropic.com`:

   ```yaml
   implementers: [agent-bot, noreply@anthropic.com]
   ```

4. Run `c-lean instructions`, because the generated text lists the protected paths.
5. Review and commit the result yourself, without an agent's `Co-authored-by` trailer.
   With step 3 in place, `HD02` blocks a commit that has the trailer and touches a
   protected file. See [who counts as the implementer](workflow.md#who-counts-as-the-implementer).

### Install a local archive

Obtain the archive and checksum from a trusted release or build machine. For Apple Silicon:

```sh
GATE_LANGUAGES=python \
GATE_ARCHIVE=/path/to/c-lean-osx-arm64.tar.gz \
./install.sh
```

Keep `c-lean-osx-arm64.tar.gz.sha256` beside the archive. Local installation does not
contact the release server; fetching missing PyYAML or Node dependencies still
needs network access. The checksum detects corruption; trust in the distributor remains
necessary because the checksum is delivered with the archive.

### Build a distribution (maintainers)

Only the build machine needs the .NET 10 SDK and the platform's native compiler:
Clang and zlib development headers on Linux, or Xcode Command Line Tools on macOS.

```sh
tools/package-release osx-arm64
# Produces the archive, its .sha256 checksum and c-lean-osx-arm64.version.
python3 tools/check_standalone.py dist/releases/c-lean-osx-arm64.tar.gz
```

Use the runtime ID matching the target platform. The Native publish profile pins a
patched compiler/runtime independently of the installed SDK; update it when servicing
releases ship. [Native AOT](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
compiles the core ahead of time, so the resulting executable requires no installed
.NET host or runtime. Normal source development still uses `dotnet build core -c Release`.

`.github/workflows/release.yml` builds and tests all four platform archives. Manual runs
produce downloadable workflow artifacts. A stable `vX.Y.Z` tag sets the CLI version
and the per-platform `c-lean-<rid>.version` file. Mirrors must serve that file under
`latest/download/` and the archive and checksum under `download/vX.Y.Z/` as well as
`latest/download/`. Set `GATE_RELEASE_TAG=vX.Y.Z` to test a tagged build locally.
The workflow publishes release assets only after
the tagged commit passes the shared conformance workflow and every platform smoke test.
The smoke test hides dotnet, Node and npm, then installs the archive,
initializes a Python project, runs file/full checks, and executes the core contract corpus.
The ordinary CI workflow also runs the Linux standalone smoke test.

#### Publish a release

1. Set the new version in the source. The tag sets only the version of the released core
   CLI, so an adapter reports whatever its source says:
   - Core: `core/src/Gate/Gate.csproj`
   - C#: `packages/csharp/src/Gate.CSharp/Gate.CSharp.csproj` and `Output/Sarif.cs` beside it
   - JavaScript and TypeScript: `package.json`, `package-lock.json` and
     `src/model/ruleTable.ts` in `packages/typescript`
   - Python: `pyproject.toml` and `gate_python/rule_table.py` in `packages/python`
2. Merge once CI passes, then tag the merged commit and push the tag, for example
   `git tag -a v0.9.0 -m "C-Lean v0.9.0"` and `git push origin v0.9.0`.

Pushing the tag publishes the release once its checks pass. Installations that track
`latest` then update themselves.

### Optional .NET tool distribution

Users already working with .NET can still install the framework-dependent tool packages:

```sh
dotnet pack core/src/Gate -c Release -o nupkg
dotnet pack packages/csharp/src/Gate.CSharp -c Release -o nupkg
dotnet tool install --global C-Lean --add-source nupkg
dotnet tool install --global C-Lean.CSharp --add-source nupkg
```

This optional route requires .NET and is not the Python installation path.

Then, in the repository to be gated:

```sh
c-lean init
```

`c-lean init` ends with a checklist of what this repository still needs and the next
step to take; `c-lean` or `c-lean help` shows the same checklist under the list of commands:

```
Setup in this repository (3 of 5 done)
  [x] gate.yaml written
  [x] architecture.yaml drafted
  [x] inside a git repository
  [ ] test command set for each language   edit tests.commands in gate.yaml (csharp)
  [ ] first change described               c-lean change new <id>

Next step: edit tests.commands in gate.yaml (csharp)
```

In a terminal the gate also draws the name C-Lean, colours the checklist, and ends `c-lean check`
with a picture of a gate standing open or shut. A pipe, a CI log and an agent get plain
lines only, so nothing is spent on decoration there. `NO_COLOR` or `GATE_ART=0` turns it
off in a terminal; `GATE_ART=1` turns it on anywhere.

In GitHub Actions the gate installs itself as an action; `c-lean init` writes this workflow:

```yaml
- uses: actions/checkout@v4
  with:
    fetch-depth: 0
- uses: mrrasmussendk/C-lean@main
  with:
    languages: python
    version: latest  # Prefer a published release tag in production.
- run: c-lean check --base "origin/${{ github.base_ref }}"
```

The action defaults to `languages: python`; set it explicitly for other or mixed projects.
It invokes `setup-dotnet` only when `csharp` is selected, and `setup-node` only for
`javascript` or `typescript`. Newly generated workflows select the project's configured languages.
For external-only projects, generated workflows use `languages: none`; install your
external adapter in the workflow before checking. Pinning the action ref and the
release `version` are separate choices.
