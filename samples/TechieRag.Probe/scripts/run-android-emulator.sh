#!/usr/bin/env bash
# Installs the probe's Debug APK on a running emulator, presses its button through the `autorun`
# intent extra (the same code path as the button), and waits for the result line in logcat
# (REQ-FN-057). Exit 0 only when the line starts with "OK". Used by .github/workflows/probe.yml and by
# the UsageGuide runbook.
#
# Permission first (repair job 1, owner fault 2 of 26 Dec 2026). On 26 Dec this script started device
# commands, turned networking on, called huggingface.co and installed the probe with nobody asking for
# it. Now it runs no device command unless its settings file allows it; otherwise it prints what it
# would do and exits 3.
#
# Settings, never the environment (repair 1226-b, 26 Dec 2026). Every permission, the model host and the
# network timeout come from a JSON settings file, by default tests/probe/probe.settings.json under the
# repository root (made from its committed template by `probe-settings.sh init`; every permission off).
# CI names its own profile: --settings tests/probe/probe.settings.ci.json (made by `probe-settings.sh
# init --profile ci`). The process environment grants nothing. The file holds exactly one object:
#   { "Emulator": {
#       "AllowDeviceCommands": false,     run device commands (adb) at all
#       "AllowNetwork": false,            turn the emulator's data and Wi-Fi on and wait for the model host
#       "AllowModelDownload": false,      start the probe with --ez allowdownload true, so it may download
#                                         its model (needs AllowNetwork; refused otherwise, exit 4)
#       "ModelHost": "huggingface.co",    the host waited for (a non-empty host name)
#       "NetworkTimeoutSeconds": 300 } }  how long to wait for it (an integer, at least 1)
# A missing or malformed file, a wrong type, a missing or unknown key, an empty host or a timeout below 1
# is refused with exit 5. Every refusal comes before any adb call and before the output folder is touched.
# Without the download leave the probe's test launch is offline and reports the missing model files; the
# probe itself allows the download only when its own bundled settings do too (the CI build's profile).
#
# The first press downloads the embedding model, so the emulator must be online first. "Booted" is
# not "online": on the API 34 image the mobile-data network came up about 25 s after boot, and a press
# before that failed with "HttpRequestException: Connection failure" (UnknownHostException
# huggingface.co; CI run 43448574999, reproduced 13 Nov 2026). So, with AllowNetwork, the script turns
# data and Wi-Fi on and waits until the emulator resolves the model host, up to NetworkTimeoutSeconds.
#   run-android-emulator.sh [--settings <file>] <apk> <out-dir> [timeout-seconds]
set -u
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../../.." && pwd)"
SETTINGS="$REPO_ROOT/tests/probe/probe.settings.json"
if [[ "${1:-}" == "--settings" ]]; then
  if [[ -z "${2:-}" ]]; then
    echo "REFUSED: --settings needs a file. No device command was run."
    exit 5
  fi
  SETTINGS="$2"
  shift 2
fi
APK="${1:-}"; OUT="${2:-}"; TIMEOUT="${3:-1200}"
PKG="com.techierathore.techierag.probe"

# The settings check. python3 -I ignores the PYTHON* variables and the current folder, so nothing in the
# environment or the working folder steers it. It prints "<device> <network> <download> <host> <timeout>".
read -r -d '' SETTINGS_CHECK <<'PYTHON'
import json, re, sys

def refuse(message):
    print(message)
    sys.exit(1)

def no_duplicates(pairs):
    keys = [key for key, _ in pairs]
    if len(keys) != len(set(keys)):
        refuse("a key appears more than once")
    return dict(pairs)

try:
    with open(sys.argv[1], encoding="utf-8") as handle:
        data = json.load(handle, object_pairs_hook=no_duplicates)
except (OSError, ValueError) as error:
    refuse("not valid JSON (%s)" % error)

expected = {"AllowDeviceCommands", "AllowNetwork", "AllowModelDownload", "ModelHost", "NetworkTimeoutSeconds"}
if not isinstance(data, dict) or set(data) != {"Emulator"} or not isinstance(data["Emulator"], dict):
    refuse("the file must hold exactly one object, Emulator")
emulator = data["Emulator"]
unknown = sorted(set(emulator) - expected)
missing = sorted(expected - set(emulator))
if unknown:
    refuse("unknown key(s) %s" % ", ".join(unknown))
if missing:
    refuse("missing key(s) %s" % ", ".join(missing))
for key in ("AllowDeviceCommands", "AllowNetwork", "AllowModelDownload"):
    if type(emulator[key]) is not bool:
        refuse("%s must be true or false" % key)
host = emulator["ModelHost"]
if type(host) is not str or not re.fullmatch(r"[A-Za-z0-9]([A-Za-z0-9.-]*[A-Za-z0-9])?", host):
    refuse("ModelHost must be a non-empty host name")
timeout = emulator["NetworkTimeoutSeconds"]
if type(timeout) is not int or timeout < 1:
    refuse("NetworkTimeoutSeconds must be an integer of at least 1")
flag = lambda key: "1" if emulator[key] else "0"
print(" ".join([flag("AllowDeviceCommands"), flag("AllowNetwork"), flag("AllowModelDownload"), host, str(timeout)]))
PYTHON

if [[ ! -f "$SETTINGS" ]]; then
  echo "REFUSED: the settings file $SETTINGS is missing; make it with samples/TechieRag.Probe/scripts/probe-settings.sh init. No device command was run."
  exit 5
fi
if ! PARSED="$(python3 -I -c "$SETTINGS_CHECK" "$SETTINGS" 2>&1)"; then
  echo "REFUSED: the settings file $SETTINGS: $PARSED. No device command was run."
  exit 5
fi
read -r ALLOW_EMULATOR ALLOW_NETWORK ALLOW_DOWNLOAD MODEL_HOST NET_TIMEOUT <<< "$PARSED"
DOWNLOAD_EXTRA=()
[[ "$ALLOW_DOWNLOAD" == "1" ]] && DOWNLOAD_EXTRA=(--ez allowdownload true)

print_plan() {
  echo "run-android-emulator.sh would run these device commands:"
  echo "  adb wait-for-device"
  echo "  adb shell getprop sys.boot_completed   (until it answers 1)"
  if [[ "$ALLOW_NETWORK" == "1" ]]; then
    echo "  adb shell svc data enable; adb shell svc wifi enable"
    echo "  adb shell ping -c 1 -W 2 $MODEL_HOST   (until it resolves, up to ${NET_TIMEOUT}s)"
  else
    echo "  (no network commands: AllowNetwork is false in $SETTINGS)"
  fi
  echo "  adb install -r ${APK:-<apk>}"
  echo "  adb logcat -c"
  if [[ "$ALLOW_DOWNLOAD" == "1" ]]; then
    echo "  adb shell am start -n $PKG/.MainActivity with extras autorun=true, allowdownload=true"
  else
    echo "  adb shell am start -n $PKG/.MainActivity with extra autorun=true (offline: no model download)"
  fi
  echo "  adb logcat -d   (until a TECHIERAG_PROBE_RESULT line, up to ${TIMEOUT}s)"
  echo "  adb exec-out screencap -p"
}

if [[ "$ALLOW_DOWNLOAD" == "1" && "$ALLOW_NETWORK" != "1" ]]; then
  echo "REFUSED: AllowModelDownload needs AllowNetwork in $SETTINGS. No device command was run."
  exit 4
fi

if [[ "$ALLOW_EMULATOR" != "1" ]]; then
  echo "NOT STARTED: set AllowDeviceCommands to true in $SETTINGS to let this script run device commands. No device command was run."
  print_plan
  exit 3
fi

if [[ -z "$APK" || -z "$OUT" ]]; then
  echo "usage: run-android-emulator.sh [--settings <file>] <apk> <out-dir> [timeout-seconds]"
  exit 2
fi

mkdir -p "$OUT"
adb wait-for-device
until [[ "$(adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" == "1" ]]; do sleep 2; done
if [[ "$ALLOW_NETWORK" == "1" ]]; then
  adb shell svc data enable >/dev/null 2>&1 || true
  adb shell svc wifi enable >/dev/null 2>&1 || true
  net_deadline=$(( $(date +%s) + NET_TIMEOUT ))
  until adb shell ping -c 1 -W 2 "$MODEL_HOST" 2>/dev/null | grep -q "^PING $MODEL_HOST ("; do
    if [[ $(date +%s) -ge $net_deadline ]]; then
      adb shell ip route > "$OUT/android-network.txt" 2>&1 || true
      echo "TECHIERAG_PROBE_RESULT: NOT RUN - the emulator could not resolve $MODEL_HOST within ${NET_TIMEOUT}s, so the model download could not start (no network in the emulator, not an app failure)" | tee "$OUT/android-result.txt"
      exit 1
    fi
    sleep 5
  done
  echo "network: the emulator resolves $MODEL_HOST"
else
  echo "network: left as it is (AllowNetwork is false in $SETTINGS)"
fi
adb install -r "$APK" || { echo "install failed"; exit 1; }
adb logcat -c
adb shell am start -n "$PKG/.MainActivity" --ez autorun true ${DOWNLOAD_EXTRA[@]+"${DOWNLOAD_EXTRA[@]}"}
deadline=$(( $(date +%s) + TIMEOUT ))
line=""
while [[ $(date +%s) -lt $deadline ]]; do
  line="$(adb logcat -d | grep -o 'TECHIERAG_PROBE_RESULT:.*' | tail -1)"
  [[ -n "$line" ]] && break
  sleep 5
done
adb logcat -d > "$OUT/android-logcat.txt"
adb exec-out screencap -p > "$OUT/android-probe.png" 2>/dev/null || true
echo "${line:-NO RESULT within ${TIMEOUT}s}" | tee "$OUT/android-result.txt"
[[ "$line" == *"TECHIERAG_PROBE_RESULT: OK"* ]]
