#!/usr/bin/env bash
# REQ-FN-055: compiles the probe for Mac Catalyst, iOS and Android in each link mode and prints one
# PASS/FAIL line per variant. Compile only: it never starts a device, emulator or simulator.
#
# Replaces tests/.artifacts/fn055/matrix.sh (stopped 2026-12-26, repair job 1, owner fault 3), which
# deleted the probe's own bin and obj folders before every build and built back into them. This script
# deletes nothing. Each variant builds into a fresh folder of its own, <out>/<variant>, through
# `dotnet build --artifacts-path`, so the intermediate and final outputs of the probe and of the
# projects it references land there and nowhere else.
#
#   build-matrix.sh <out-dir> <variant>...
#     <out-dir>  a folder strictly inside this repository's tests/.artifacts; created when missing;
#                refused when it escapes, or it or a folder above it (up to tests) is a link
#     <variant>  catNone catRel catRelNoStub catDbg catDbgFull iosNone iosDbg android
#                refused when <out-dir>/<variant> already exists
# Exit: 0 when every variant passed, 1 when one failed, 2 for a refused folder or unknown variant.
set -u
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROBE_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
REPO="$(cd "$PROBE_DIR/../.." && pwd)"
PROJECT="$PROBE_DIR/TechieRag.Probe.csproj"
ARTIFACTS="$REPO/tests/.artifacts"

# Lexical absolute path: resolves "." and ".." without touching the disk.
normalize() {
  local path="$1" part result=""
  [[ "$path" != /* ]] && path="$PWD/$path"
  local IFS='/'
  for part in $path; do
    case "$part" in
      ""|".") ;;
      "..") result="${result%/*}" ;;
      *) result="$result/$part" ;;
    esac
  done
  echo "${result:-/}"
}

# Prints the first existing folder from $REPO/tests down to $1 that is a symbolic link.
first_link() {
  local target="$1" current="$REPO/tests" rest part
  [[ -L "$current" ]] && { echo "$current"; return; }
  rest="${target#"$REPO/tests"}"
  local IFS='/'
  for part in $rest; do
    [[ -z "$part" ]] && continue
    current="$current/$part"
    [[ -e "$current" || -L "$current" ]] || break
    [[ -L "$current" ]] && { echo "$current"; return; }
  done
}

refuse() { echo "REFUSED: $*" >&2; exit 2; }

[[ $# -ge 2 ]] || refuse "usage: build-matrix.sh <out-dir> <variant>..."
OUT="$(normalize "$1")"; shift
case "$OUT" in
  "$ARTIFACTS"/?*) ;;
  *) refuse "$OUT is not strictly inside $ARTIFACTS" ;;
esac
link="$(first_link "$OUT")"
[[ -z "$link" ]] || refuse "$link is a symbolic link"

for variant in "$@"; do
  case "$variant" in
    catNone|catRel|catRelNoStub|catDbg|catDbgFull|iosNone|iosDbg|android) ;;
    *) refuse "unknown variant $variant" ;;
  esac
  [[ -e "$OUT/$variant" || -L "$OUT/$variant" ]] && refuse "$OUT/$variant already exists; name a new <out-dir>"
done

mkdir -p "$OUT"
link="$(first_link "$OUT")"
[[ -z "$link" ]] || refuse "$link is a symbolic link"

failed=0
run() {
  local name="$1"; shift
  local dir="$OUT/$name" log result stub output reason=""
  mkdir "$dir" || { echo "$name FAIL could not create $dir"; failed=1; return; }
  log="$dir/build.log"
  touch "$dir/.started"
  if dotnet build "$PROJECT" -p:ValidateXcodeVersion=false --artifacts-path "$dir" "$@" > "$log" 2>&1; then result=PASS; else result=FAIL; reason="build failed"; fi
  stub=$(find "$dir" -name onnx-customops-stub.a 2>/dev/null | wc -l | tr -d ' ')
  case "$name" in
    android) output=$(find "$dir/bin" -name '*-Signed.apk' 2>/dev/null | head -1) ;;
    *)       output=$(find "$dir/bin" -type d -name '*.app' 2>/dev/null | head -1) ;;
  esac
  if [[ "$result" == PASS && -z "$output" ]]; then result=FAIL; reason="no app or APK under $dir/bin"; fi
  # The probe's own bin and obj must not be written by a build of this matrix.
  local stray
  stray=$(find "$PROBE_DIR/bin" "$PROBE_DIR/obj" -newer "$dir/.started" -type f 2>/dev/null | head -3 | tr '\n' ' ')
  if [[ -n "$stray" ]]; then result=FAIL; reason="wrote into the probe's own output folders: $stray"; fi
  echo "$name $result stub=$stub output=${output:-none} ${reason} $(grep -m1 -o 'Undefined symbols.*\|_RegisterCustomOps[^ ]*\|error [A-Z0-9]*: .\{0,160\}' "$log" | tr '\n' ' ')"
  [[ "$result" == PASS ]] || failed=1
}

for n in "$@"; do
  case $n in
    catNone)  run $n -f net10.0-maccatalyst -r maccatalyst-arm64 -c Release -p:MtouchLink=None -p:UseInterpreter=true -p:ProbeHead=net10.0-maccatalyst ;;
    catRel)   run $n -f net10.0-maccatalyst -r maccatalyst-arm64 -c Release -p:ProbeHead=net10.0-maccatalyst ;;
    catRelNoStub) run $n -f net10.0-maccatalyst -r maccatalyst-arm64 -c Release -p:TechieRagDisableOnnxCustomOpsStub=true -p:ProbeHead=net10.0-maccatalyst ;;
    catDbg)   run $n -f net10.0-maccatalyst -r maccatalyst-arm64 -c Debug -p:ProbeHead=net10.0-maccatalyst ;;
    catDbgFull) run $n -f net10.0-maccatalyst -r maccatalyst-arm64 -c Debug -p:MtouchLink=Full -p:ProbeHead=net10.0-maccatalyst ;;
    iosNone)  run $n -f net10.0-ios -r iossimulator-arm64 -c Release -p:MtouchLink=None -p:UseInterpreter=true -p:ProbeHead=net10.0-ios ;;
    iosDbg)   run $n -f net10.0-ios -r iossimulator-arm64 -c Debug -p:ProbeHead=net10.0-ios ;;
    android)  run $n -f net10.0-android -c Debug -p:ProbeHead=net10.0-android ;;
  esac
done
exit $failed
