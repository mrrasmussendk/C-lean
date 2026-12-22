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
select the adapter in your workflow. For projects using Node's built-in test
runner, merge the relevant settings below into `gate.yaml`.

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

### Verify where a release was built

Releases after v0.4.0 carry a signed attestation naming the workflow and tag that built
each archive. Unlike the checksum, it cannot be replaced together with the archive.
Check it with the [GitHub CLI](https://cli.github.com/) before a local installation:

```sh
gh attestation verify c-lean-osx-arm64.tar.gz --repo mrrasmussendk/c-lean \
  --signer-workflow mrrasmussendk/c-lean/.github/workflows/release.yml
```

The installer and automatic updates check only the SHA-256 file, not the attestation.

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
It attests each archive in the job that built it and verifies all four before uploading.
Turn on immutable releases in the repository settings so published assets and tags cannot change.
The smoke test hides dotnet, Node and npm, then installs the archive,
initializes a Python project, runs file/full checks, and executes the core contract corpus.
The ordinary CI workflow also runs the Linux standalone smoke test.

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
