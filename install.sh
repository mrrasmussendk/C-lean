#!/bin/sh
# Install a standalone C-Lean release. Python and Node users need no .NET installation.
# GATE_LANGUAGES=python|javascript|typescript|csharp|none (comma/space separated; default: detected toolchains)
# GATE_VERSION=latest|vX.Y.Z, GATE_HOME=~/.gate, GATE_BIN=~/.local/bin
# GATE_AUTO_UPDATE=0 disables daily checks for a latest installation.
# GATE_ARCHIVE=/path/to/c-lean-<rid>.tar.gz (requires adjacent .sha256; no release download)
# GATE_RELEASE_URL=https://github.com/<owner>/<repo>/releases (optional mirror)
set -eu
set -f
unset CDPATH
say() { printf 'gate install: %s\n' "$1"; }
fail() { printf 'gate install: %s\n' "$1" >&2; exit 1; }
have() { command -v "$1" >/dev/null 2>&1; }
fetch() {
  if have curl; then curl -q -fsSL --proto-redir =https --connect-timeout 10 --max-time 180 -o "$2" -- "$1";
  elif have wget; then wget -T 30 -t 2 -qO "$2" -- "$1";
  else fail "install curl or wget to download a release, or set GATE_ARCHIVE to a local archive."; fi
}
hash() {
  if have sha256sum; then sha256sum "$1";
  elif have shasum; then shasum -a 256 "$1";
  else fail "install sha256sum or shasum to verify the release."; fi
}
case "$(uname -s)" in Darwin) os=osx ;; Linux) os=linux ;; *) fail "use Linux or macOS; on Windows use WSL." ;; esac
case "$(uname -m)" in x86_64|amd64) arch=x64 ;; aarch64|arm64) arch=arm64 ;; *) fail "no release for this CPU architecture." ;; esac
rid="$os-$arch"
mode="${1:-install}"
today="$(date -u +%Y-%m-%d)"
case "$mode" in
  install)
    version="${GATE_VERSION:-${GATE_REF:-latest}}"
    release_url="${GATE_RELEASE_URL:-https://github.com/mrrasmussendk/C-lean/releases}"
    install_home="${GATE_HOME:-$HOME/.gate}"
    install_bin="${GATE_BIN:-$HOME/.local/bin}"
    archive="${GATE_ARCHIVE:-}"
    automatic="${GATE_AUTO_UPDATE:-1}"
    case "$release_url" in http://*) automatic=0 ;; esac
    # Resolve paths before changing directories. Never update or reset a source checkout.
    mkdir -p "$install_home" "$install_bin"
    install_home="$(cd "$install_home" && pwd -P)"
    install_bin="$(cd "$install_bin" && pwd -P)"
    ;;
  --auto|--check|--update)
    # Only use settings from the installed copy, never the project or ambient installer overrides.
    cd "$(dirname "$0")" || exit 1
    previous="$(cd ../.. && pwd -P)"
    install_home="$(cd "$previous/../.." && pwd -P)"
    {
      IFS= read -r installed
      IFS= read -r release_url
      IFS= read -r GATE_LANGUAGES
      IFS= read -r automatic
    } < update.conf
    archive=
    ;;
  *) fail "unexpected installer argument: $mode" ;;
esac

# Serialize manual installs and background jobs. A killed installer may leave a dead PID.
lock="$install_home/.install-lock"
if ! ln -s "$$" "$lock" 2>/dev/null; then
  owner="$(readlink "$lock" || true)"
  case "$owner" in ''|*[!0-9]*) fail "cannot acquire the installation lock." ;; esac
  if kill -0 "$owner" 2>/dev/null; then fail "another installation is running."; fi
  rm -f "$lock"
  ln -s "$$" "$lock" || fail "another installation is running."
fi
stage=
pending=
cleanup() {
  if [ -n "$pending" ]; then rm -rf "$pending"; fi
  if [ -n "$stage" ]; then rm -rf "$stage"; fi
  if [ "$(readlink "$lock")" = "$$" ]; then rm -f "$lock"; fi
}
trap cleanup EXIT
trap 'exit 1' HUP INT TERM
stage="$(mktemp -d "$install_home/.install.XXXXXX")"
if [ "$mode" != install ]; then
  [ "$(cat "$install_home/current")" = "$previous" ] || fail "this installation is no longer active."
  if [ "$mode" = --auto ]; then
    [ "$automatic" != 0 ] && [ "$(cat last-check)" != "$today" ] || exit 0
    printf '%s\n' "$today" > last-check
  fi
  fetch "$release_url/latest/download/c-lean-$rid.version" "$stage/latest" || fail "cannot check for updates."
  # Accept only stable numeric triples. Compare each component numerically, including 9 -> 10.
  newer="$(awk -F. -v current="$installed" '
    NR != 1 || NF != 3 {exit 1}
    {
      split(current, old, ".")
      for (i=1; i<=3; i++) {
        if ($i !~ /^(0|[1-9][0-9]*)$/ || $i > 65534) exit 1
        if (!order) order = $i - old[i]
      }
      if (order > 0) print $0
    }
    END {if (NR != 1) exit 1}' "$stage/latest")" || fail "invalid release version."
  if [ -z "$newer" ]; then say "$installed is up to date."; exit 0; fi
  say "update available: $installed -> $newer"
  if [ "$mode" = --check ]; then exit 0; fi
  version="v$newer"
fi
if [ -z "$archive" ]; then
  case "$version" in
    latest) download="$release_url/latest/download" ;;
    *[!a-zA-Z0-9._-]*|'') fail "GATE_VERSION must be latest or a release tag, such as v0.1.0." ;;
    *) download="$release_url/download/$version" ;;
  esac
  archive="$stage/c-lean-$rid.tar.gz"
  say "downloading standalone $rid release ($version)"
  fetch "$download/c-lean-$rid.tar.gz" "$archive" || fail "no standalone release was downloaded. Check GATE_VERSION and release assets, or use GATE_ARCHIVE. No .NET SDK will be downloaded."
  fetch "$download/c-lean-$rid.tar.gz.sha256" "$archive.sha256" || fail "cannot download the release checksum."
fi
[ -f "$archive" ] && [ -f "$archive.sha256" ] || fail "GATE_ARCHIVE needs an archive and its adjacent .sha256 file."
expected="$(awk 'NR == 1 {print $1}' "$archive.sha256")"
[ "${#expected}" -eq 64 ] || fail "the release checksum is not a SHA-256 digest."
case "$expected" in *[!a-fA-F0-9]*) fail "the release checksum is not a SHA-256 digest." ;; esac
actual="$(hash "$archive" | awk '{print $1}')"
[ "$actual" = "$expected" ] || fail "release checksum mismatch; nothing was activated."
tar -tzf "$archive" > "$stage/members" || fail "cannot read the release archive."
# Published bundles contain only files/directories under c-lean; refuse traversal before extraction.
awk '($0 !~ /^c-lean\// || $0 ~ /(^|\/)\.\.(\/|$)/) {bad=1} END {exit bad}' "$stage/members" || fail "invalid release archive paths."
tar -xzf "$archive" -C "$stage" || fail "cannot unpack the release archive."
bundle="$stage/c-lean"
[ -f "$bundle/runtime-id" ] && [ "$(cat "$bundle/runtime-id")" = "$rid" ] || fail "the archive does not target $rid."
[ -x "$bundle/core/native/gate" ] || fail "the release has no standalone core executable."
if ! "$bundle/core/bin/gate" version > "$stage/version.log" 2>&1; then
  cat "$stage/version.log" >&2
  fail "this release cannot run on this OS; check its platform requirements in docs/installation.md."
fi
reported="$(awk 'NR == 1 {print $1}' "$stage/version.log")"
if [ "$mode" != install ] && [ "$reported" != "$newer" ]; then
  fail "downloaded version does not match $newer."
fi
languages="$(printf '%s' "${GATE_LANGUAGES:-auto}" | tr ',' ' ')"
if [ "$languages" = auto ]; then
  languages=
  if have python3; then languages="$languages python"; fi
  if have node && have npm; then
    languages="$languages typescript"
    if [ -x "$bundle/packages/javascript/bin/gate-javascript" ]; then languages="$languages javascript"; fi
  fi
  if have dotnet; then languages="$languages csharp"; fi
fi
[ -n "$(printf '%s' "$languages" | tr -d ' ')" ] || languages=none
node_built=no
for language in $languages; do
  case "$language" in
    none) ;;
    python)
      have python3 || fail "the Python adapter needs python3."
      python3 -c 'import sys; sys.exit(sys.version_info < (3, 13))' || fail "the Python adapter needs Python 3.13 or later."
      if ! python3 -c 'import yaml' 2>/dev/null; then
        say "creating an isolated environment for the Python adapter"
        python3 -m venv "$bundle/packages/python/.venv" || fail "install Python venv support, or install PyYAML in your active environment."
        "$bundle/packages/python/.venv/bin/python3" -m pip install --quiet PyYAML || fail "PyYAML installation failed."
      fi
      ;;
    javascript|typescript)
      [ "$node_built" = no ] || continue
      have node && have npm || fail "the Node adapters need Node 22+ and npm."
      node -e 'process.exit(Number(process.versions.node.split(".")[0]) < 22 ? 1 : 0)' || fail "the Node adapters need Node 22 or later."
      say "building the Node adapters"
      (cd "$bundle/packages/typescript" && npm ci --silent && npm run --silent build) || fail "the Node adapters did not build."
      node_built=yes
      ;;
    csharp)
      have dotnet || fail "only the C# adapter requires the .NET 10 SDK. Install it, or select GATE_LANGUAGES=python, javascript or typescript."
      "$bundle/packages/csharp/bin/gate-csharp" --version || fail "the C# adapter did not build."
      ;;
    *) fail "unknown language '$language'; use python, javascript, typescript, csharp, or none for the core only." ;;
  esac
done
# Keep each completed installation separate; a failed preparation leaves existing commands usable.
release_dir="$install_home/releases/$actual-$(basename "$stage")"
mkdir -p "$install_home/releases"
mv "$bundle" "$release_dir"
pending="$release_dir"
# Virtualenv scripts contain absolute shebangs; the adapter invokes its python binary directly.
for language in $languages; do
  [ "$language" != none ] || continue
  "$release_dir/packages/$language/bin/gate-$language" --version >/dev/null || fail "$language adapter cannot run after installation."
done
quote() { printf '%s' "$1" | sed "s/'/'\\\\''/g"; }
# The release-local updater is the packaged installer. Pins and local archives never track latest.
if [ "$mode" != install ] || { [ "$version" = latest ] && [ -z "${GATE_ARCHIVE:-}" ]; }; then
  if [ -f "$release_dir/core/native/update" ]; then
    (umask 077; printf '%s\n' "$reported" "$release_url" "$languages" "$automatic" > "$release_dir/core/native/update.conf")
    if [ "$automatic" != 0 ]; then printf '%s\n' "$today" > "$release_dir/core/native/last-check"; fi
  elif [ "$mode" != install ]; then
    fail "the new release lacks a built-in updater."
  fi
fi

# All launchers share one pointer. A single rename switches the CLI and its adapters together.
command_for() {
  {
    printf "#!/bin/sh\nIFS= read -r release < '%s' || exit 2\n" "$(quote "$install_home/current")"
    printf 'exec "$release/%s" "$@"\n' "$2"
  } > "$stage/command"
  chmod +x "$stage/command"
  mv "$stage/command" "$install_bin/$1"
}
if [ "$mode" = install ]; then
  command_for c-lean core/bin/gate
  command_for gate core/bin/gate
  for language in $languages; do
    [ "$language" != none ] || continue
    command_for "gate-$language" "packages/$language/bin/gate-$language"
  done
  if have python3 && python3 -c 'import yaml' 2>/dev/null; then
    command_for gate-corpus harness/bin/gate-corpus
  fi
fi
[ "$(readlink "$lock")" = "$$" ] || fail "installation lock lost."
printf '%s\n' "$release_dir" > "$stage/current"
pending=
mv -f "$stage/current" "$install_home/current"
if [ "$mode" != install ]; then say "updated to $reported."; exit 0; fi
say "installed standalone c-lean and adapters:$languages in $install_bin"
case ":$PATH:" in *":$install_bin:"*) ;; *) say "add it to your PATH, here and in your shell profile: export PATH=\"$install_bin:\$PATH\"" ;; esac
say "next, in your project: c-lean init"
