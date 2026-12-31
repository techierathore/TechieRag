#!/usr/bin/env bash
# Makes the probe's test settings file beside the tests from its committed template (REQ-FN-057;
# repair 1226-b, 26 Dec 2026). The repository ignores *.json, so a clean checkout has only the
# templates; run this once before run-android-emulator.sh.
#
#   probe-settings.sh init [--profile ci] [--root <dir>]
#
#   init                 tests/probe/probe.settings.json.in    -> tests/probe/probe.settings.json
#                        (every permission off: no device commands, no network, no download)
#   init --profile ci    tests/probe/probe.settings.ci.json.in -> tests/probe/probe.settings.ci.json
#                        (CI's own profile: device commands, network and download allowed)
#   --root <dir>         the repository root (default: the root this script sits in)
#
# A settings file that already exists is never changed, so a developer's own choices are kept. Edit
# the made file, never the template, to give run-android-emulator.sh a permission on this machine.
# The probe app's own appsettings.json is made by its build (ProbeSettings.targets), not by this script.
set -u
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
PROFILE=""
COMMAND="${1:-}"
if [[ "$COMMAND" != "init" ]]; then
  echo "usage: probe-settings.sh init [--profile ci] [--root <dir>]"
  exit 2
fi
shift
while [[ $# -gt 0 ]]; do
  case "$1" in
    --profile)
      [[ "${2:-}" == "ci" ]] || { echo "probe-settings.sh: the only profile is ci"; exit 2; }
      PROFILE=".ci"; shift 2 ;;
    --root)
      [[ -n "${2:-}" && -d "${2:-}" ]] || { echo "probe-settings.sh: --root needs an existing folder"; exit 2; }
      ROOT="$(cd "$2" && pwd)"; shift 2 ;;
    *)
      echo "usage: probe-settings.sh init [--profile ci] [--root <dir>]"
      exit 2 ;;
  esac
done

TARGET="$ROOT/tests/probe/probe.settings$PROFILE.json"
TEMPLATE="$TARGET.in"
if [[ -e "$TARGET" ]]; then
  echo "kept: $TARGET already exists"
  exit 0
fi
if [[ ! -f "$TEMPLATE" ]]; then
  echo "probe-settings.sh: the template $TEMPLATE is missing"
  exit 1
fi

# noclobber: never overwrite a file that appeared in the meantime.
set -o noclobber
if ! cat "$TEMPLATE" > "$TARGET"; then
  echo "probe-settings.sh: could not write $TARGET"
  exit 1
fi
echo "made: $TARGET from $(basename "$TEMPLATE")"
