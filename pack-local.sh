#!/usr/bin/env bash
# pack-local.sh - makes all nine TechieRag packages on this Mac from the code as it stands, so an app can use
# today's TechieRag without waiting for a GitHub release (REQ-FN-082 to REQ-FN-084, BRD-307 to BRD-309).
#
#   bash pack-local.sh                 make the nine packages, check them, keep the last two local versions
#   bash pack-local.sh --version-only  reserve and print the next local version, make nothing
#   bash pack-local.sh --prune-only    remove the local versions older than the last two, make nothing
#
# Run it on the Mac mini. The Media and Local packages carry native libraries for macOS and Mac Catalyst that
# only a Mac can compile, so a Windows machine cannot make them. Native parts that did not change are not
# compiled again: their build folders are kept in nupkg/local/.build between runs.
#
# The version: <next patch after the highest published version>-local.<N>, shared by all nine packages of one
# run. N only ever rises (kept in nupkg/local/last-local-number.txt and checked against the package store), so
# a version is never used twice and an app's package store can never hand back an older copy under it.
#
# Where: nupkg/local (git ignores nupkg/). Only versions listed in nupkg/local/made-versions.txt - the ones
# this command made - are ever removed, from that folder and from this machine's package store
# (~/.nuget/packages). No other package and no published version is touched.
#
# Settings for tests (never needed by a developer):
#   TECHIERAG_LOCAL_OUT    the output folder (default: nupkg/local in this repository)
#   TECHIERAG_LOCAL_STORE  the package store (default: $NUGET_PACKAGES or ~/.nuget/packages)
#   NUGET_FLAT_BASE        where published versions are read (default: nuget.org; a folder path for tests)
#   TECHIERAG_LOCAL_LOCKF  the lockf program (default /usr/bin/lockf; a missing path uses the python3 lock)
#   TECHIERAG_LOCAL_WAIT   seconds to wait for another run of this command (default 900; 0 stops at once)
#
# One run at a time: every mode runs under the system lock on nupkg/local/.pack-local.lockfile, so two runs can
# never get the same number. A second run waits for the first, or stops with a sentence when the wait is over; the
# system releases the lock when a run ends, killed or not, so nothing is ever taken over or removed.
#
# This command never publishes, tags or commits anything; the GitHub release workflows do not use it.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
OUT="${TECHIERAG_LOCAL_OUT:-$ROOT/nupkg/local}"
STORE="${TECHIERAG_LOCAL_STORE:-${NUGET_PACKAGES:-$HOME/.nuget/packages}}"
FLAT="${NUGET_FLAT_BASE:-https://api.nuget.org/v3-flatcontainer}"
KEEP=2
MODE="${1:-pack}"
PROJECTS="TechieRag TechieRag.Embedded TechieRag.Telemetry TechieRag.Agents TechieRag.Local TechieRag.PgVector TechieRag.Qdrant TechieRag.Media TechieRag.Terminals"
LEDGER="$OUT/made-versions.txt"
COUNTER="$OUT/last-local-number.txt"

fail() { echo "pack-local: $*" >&2; exit 1; }
lower() { printf '%s' "$1" | tr '[:upper:]' '[:lower:]'; }

# Every version known to be published: nuget.org (or the test folder), the csproj files, the release notes and the non-local
# versions already in the package store, so the local version stays above them even with no network.
published_versions() {
  local project id url body
  for project in $PROJECTS; do
    id="$(lower "$project")"
    url="$FLAT/$id/index.json"
    if [[ "$url" == /* ]]; then
      body="$(cat "$url" 2>/dev/null || true)"
    else
      body="$(curl -sS --fail --max-time 15 "$url" 2>/dev/null || true)"
    fi
    printf '%s' "$body" | tr -d ' \n\r\t' | sed -n 's/.*"versions":\[\(.*\)\].*/\1/p' | tr ',' '\n' | tr -d '"'
    echo
    if [ -d "$STORE/$id" ]; then ls "$STORE/$id" | grep -v -- '-local\.' || true; fi
  done
  sed -n 's:.*<Version>\([0-9][^<]*\)</Version>.*:\1:p' "$ROOT"/src/*/*.csproj
  # The release notes name every release, GitHub Packages included, which nuget.org may not show yet.
  if [ -f "$ROOT/RELEASE-NOTES.md" ]; then sed -n 's/^## \([0-9][0-9]*\.[0-9][0-9]*\.[0-9][0-9]*\).*/\1/p' "$ROOT/RELEASE-NOTES.md"; fi
}

# The highest local number this machine has seen: the counter, the store and the output folder.
highest_local_number() {
  {
    [ -f "$COUNTER" ] && cat "$COUNTER"
    local project id
    for project in $PROJECTS; do
      id="$(lower "$project")"
      if [ -d "$STORE/$id" ]; then ls "$STORE/$id" | sed -n 's/.*-local\.\([0-9][0-9]*\)$/\1/p'; fi
    done
    if [ -d "$OUT" ]; then ls "$OUT" | sed -n 's/.*-local\.\([0-9][0-9]*\)\.s\{0,1\}nupkg$/\1/p'; fi
    echo 0
  } | grep -E '^[0-9]+$' | sort -n | tail -1
}

# Reserves the next local version (writes the counter first) and prints it.
next_version() {
  local highest major minor patch number
  highest="$(published_versions | sed '/^$/d' | sed 's/[-+].*//' | grep -E '^[0-9]+\.[0-9]+\.[0-9]+$' | sort -V | tail -1)"
  [ -n "$highest" ] || fail "no published or project version found to build on"
  IFS=. read -r major minor patch <<< "$highest"
  number=$(( $(highest_local_number) + 1 ))
  mkdir -p "$OUT"
  echo "$number" > "$COUNTER"
  echo "$major.$minor.$((patch + 1))-local.$number"
}

# Removes the local versions this command made, apart from the last two, from the output folder and the store.
prune() {
  [ -f "$LEDGER" ] || return 0
  local sorted count drop version project id kept
  sorted="$(sed '/^$/d' "$LEDGER" | awk -F'-local.' '{ print $2 " " $0 }' | sort -n | cut -d' ' -f2 | uniq)"
  count="$(printf '%s\n' "$sorted" | sed '/^$/d' | wc -l | tr -d ' ')"
  [ "$count" -gt "$KEEP" ] || return 0
  drop=$((count - KEEP))
  for version in $(printf '%s\n' "$sorted" | head -n "$drop"); do
    case "$version" in *-local.*) ;; *) continue ;; esac
    for project in $PROJECTS; do
      id="$(lower "$project")"
      rm -f "$OUT/$project.$version.nupkg" "$OUT/$project.$version.snupkg"
      if [ -d "$STORE/$id/$version" ]; then rm -rf "${STORE:?}/$id/$version"; fi
    done
    echo "pack-local: removed the older local version $version"
  done
  kept="$(printf '%s\n' "$sorted" | tail -n "$KEEP")"
  printf '%s\n' "$kept" > "$LEDGER"
}

WAIT="${TECHIERAG_LOCAL_WAIT:-900}"
LOCKFILE="$OUT/.pack-local.lockfile"
LOCKF="${TECHIERAG_LOCAL_LOCKF:-/usr/bin/lockf}"   # tests name a missing path to run the python3 fallback

# One run at a time, under a lock the system holds for the program and releases by itself when it ends,
# however it ends (no takeover, nothing removed): the command runs itself again inside /usr/bin/lockf, or inside
# python3 with fcntl.flock where lockf is missing (Linux). Exit 75 means the wait ran out.
if [ -z "${TECHIERAG_LOCAL_LOCKED:-}" ]; then
  mkdir -p "$OUT"
  self="$ROOT/$(basename "${BASH_SOURCE[0]}")"
  if [ -x "$LOCKF" ]; then
    if [ "$WAIT" -gt 0 ] && ! "$LOCKF" -s -k -t 0 "$LOCKFILE" true; then
      echo "pack-local: another pack-local.sh is running; waiting up to $WAIT s for it" >&2
    fi
    rc=0
    TECHIERAG_LOCAL_LOCKED=1 "$LOCKF" -s -k -t "$WAIT" "$LOCKFILE" bash "$self" "$@" || rc=$?
  else
    rc=0
    TECHIERAG_LOCAL_LOCKED=1 python3 -c '
import fcntl, subprocess, sys, time
path, wait, cmd = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
handle = open(path, "a")
deadline = time.time() + wait
while True:
    try:
        fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        break
    except OSError:
        if time.time() >= deadline:
            sys.exit(75)
        time.sleep(0.5)
sys.exit(subprocess.call(cmd))
' "$LOCKFILE" "$WAIT" bash "$self" "$@" || rc=$?
  fi
  [ "$rc" -eq 75 ] && fail "another pack-local.sh is running; try again when it has finished"
  exit "$rc"
fi

case "$MODE" in
  --version-only) next_version; exit 0 ;;
  --prune-only) prune; exit 0 ;;
  pack) ;;
  *) fail "unknown option '$MODE' (use no option, --version-only or --prune-only)" ;;
esac

[ "$(uname -s)" = "Darwin" ] || fail "run this on the Mac mini: the Media and Local native libraries are compiled only on a Mac"
command -v dotnet >/dev/null || fail "dotnet is not on PATH"

started=$(date +%s)
version="$(next_version)"
build="$OUT/.build"
stage="$OUT/.staging-$version"
mkdir -p "$build" "$stage"
echo "pack-local: making the nine TechieRag packages at $version (build cache: $build)"

# One solution file naming the nine packages, so they build once, in parallel, sharing their references.
solution="$build/pack-local.slnx"
{
  echo "<Solution>"
  for project in $PROJECTS; do echo "  <Project Path=\"$ROOT/src/$project/$project.csproj\" />"; done
  echo "</Solution>"
} > "$solution"

log="$build/pack-$version.log"
if ! dotnet pack "$solution" --configuration Release --artifacts-path "$build" -nodeReuse:false \
      -p:Version="$version" -p:PackageOutputPath="$stage" > "$log" 2>&1; then
  grep -E 'error|warning MSB' "$log" | tail -20 >&2 || true
  rm -rf "$stage"
  fail "the pack failed; the whole log is $log"
fi

made="$(ls "$stage"/*.nupkg 2>/dev/null | grep -vc '\.symbols\.nupkg$' || true)"
[ "$made" -eq 9 ] || { rm -rf "$stage"; fail "expected 9 packages, found $made in $stage (log: $log)"; }

# The release workflows' own check: every assembly carries this version, Media holds its three native files,
# Local its GGUF engine for macOS and Mac Catalyst.
if ! dotnet run "$ROOT/.github/workflows/scripts/check-package-assembly-versions.cs" -- "$stage" "$version" > "$build/check-$version.log" 2>&1; then
  cat "$build/check-$version.log" >&2
  rm -rf "$stage"
  fail "the package check failed"
fi

mv "$stage"/* "$OUT"/
rmdir "$stage"
echo "$version" >> "$LEDGER"
prune

elapsed=$(( $(date +%s) - started ))
echo
echo "pack-local: done"
echo "  version : $version"
echo "  time    : $((elapsed / 60)) min $((elapsed % 60)) s"
echo "  folder  : $OUT"
echo "  use it  : add the folder as a package source in the app's nuget.config, then"
echo "            <PackageReference Include=\"TechieRag\" Version=\"$version\" />  (the same version for every TechieRag package)"
