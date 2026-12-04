#!/bin/sh
# Install a standalone C-Lean release. Python/TypeScript users need no .NET installation.
# GATE_LANGUAGES=python|typescript|csharp|none (comma/space separated; default: detected toolchains)
# GATE_VERSION=latest|vX.Y.Z, GATE_HOME=~/.gate, GATE_BIN=~/.local/bin
# GATE_ARCHIVE=/path/to/c-lean-<rid>.tar.gz (requires adjacent .sha256; no release download)
# GATE_RELEASE_URL=https://github.com/<owner>/<repo>/releases (optional mirror)
set -eu
set -f
say() { printf 'gate install: %s\n' "$1"; }
fail() { printf 'gate install: %s\n' "$1" >&2; exit 1; }
have() { command -v "$1" >/dev/null 2>&1; }
fetch() {
  if have curl; then curl -fsSL "$1" -o "$2";
  elif have wget; then wget -qO "$2" "$1";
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
version="${GATE_VERSION:-${GATE_REF:-latest}}"
release_url="${GATE_RELEASE_URL:-https://github.com/mrrasmussendk/C-lean/releases}"
install_home="${GATE_HOME:-$HOME/.gate}"
install_bin="${GATE_BIN:-$HOME/.local/bin}"
# Resolve paths before changing directories. Never update or reset a source checkout.
mkdir -p "$install_home" "$install_bin"
install_home="$(cd "$install_home" && pwd)"
install_bin="$(cd "$install_bin" && pwd)"
stage="$(mktemp -d "$install_home/.install.XXXXXX")"
trap 'rm -rf "$stage"' EXIT HUP INT TERM
archive="${GATE_ARCHIVE:-}"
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
languages="$(printf '%s' "${GATE_LANGUAGES:-auto}" | tr ',' ' ')"
if [ "$languages" = auto ]; then
  languages=
  if have python3; then languages="$languages python"; fi
  if have node && have npm; then languages="$languages typescript"; fi
  if have dotnet; then languages="$languages csharp"; fi
fi
[ -n "$(printf '%s' "$languages" | tr -d ' ')" ] || languages=none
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
    typescript)
      have node && have npm || fail "the TypeScript adapter needs Node 22+ and npm."
      node -e 'process.exit(Number(process.versions.node.split(".")[0]) < 22 ? 1 : 0)' || fail "the TypeScript adapter needs Node 22 or later."
      say "building the TypeScript adapter"
      (cd "$bundle/packages/typescript" && npm ci --silent && npm run --silent build) || fail "the TypeScript adapter did not build."
      ;;
    csharp)
      have dotnet || fail "only the C# adapter requires the .NET 10 SDK. Install it, or select GATE_LANGUAGES=python or typescript."
      "$bundle/packages/csharp/bin/gate-csharp" --version || fail "the C# adapter did not build."
      ;;
    *) fail "unknown language '$language'; use python, typescript, csharp, or none for the core only." ;;
  esac
done
# Keep each completed installation separate; a failed preparation leaves existing commands usable.
release_dir="$install_home/releases/$actual-$(basename "$stage")"
mkdir -p "$install_home/releases"
mv "$bundle" "$release_dir"
# Virtualenv scripts contain absolute shebangs; the adapter invokes its python binary directly.
for language in $languages; do
  [ "$language" != none ] || continue
  "$release_dir/packages/$language/bin/gate-$language" --version >/dev/null || fail "$language adapter cannot run after installation."
done
quote() { printf '%s' "$1" | sed "s/'/'\\\\''/g"; }
command_for() {
  printf "#!/bin/sh\nexec '%s' \"\$@\"\n" "$(quote "$2")" > "$stage/command"
  chmod +x "$stage/command"
  mv "$stage/command" "$install_bin/$1"
}
command_for c-lean "$release_dir/core/bin/gate"
command_for gate "$release_dir/core/bin/gate"
for language in $languages; do
  [ "$language" != none ] || continue
  command_for "gate-$language" "$release_dir/packages/$language/bin/gate-$language"
done
if have python3 && python3 -c 'import yaml' 2>/dev/null; then
  command_for gate-corpus "$release_dir/harness/bin/gate-corpus"
fi
say "installed standalone c-lean and adapters:$languages in $install_bin"
case ":$PATH:" in *":$install_bin:"*) ;; *) say "add $install_bin to your PATH." ;; esac
say "next, in your project: c-lean init"
