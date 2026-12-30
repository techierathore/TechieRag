#!/usr/bin/env bash
# Names the tests that failed on the run page, as error annotations, which can be read without signing in
# (the job's log cannot). Owner fault of 30 Dec 2026: run 52748593993 failed in "Run tests" and its page said
# only "Process completed with exit code 1".
#
#   annotate-failed-tests.sh <log>
#     <log>  what `dotnet test --verbosity normal` printed (the test step pipes it through tee)
#
# One annotation per failed test: its name and the first line of its message. GitHub shows at most ten error
# annotations of one step, so with more than ten failed tests the tenth names all the rest. A log without a
# failed test (the test host died) or no log at all gets one annotation that says so. Always exits 0: the test
# step itself is what fails the job.
set -u
LOG="${1:-}"
STOPPED="::error title=Tests stopped without naming a failed test::"
# An annotation is one line: % and line ends are written the way GitHub's commands ask for.
escape() { sed -e 's/%/%25/g' -e 's/\r//g'; }

if [[ -z "$LOG" || ! -s "$LOG" ]]; then
  echo "${STOPPED}No test output was written to ${LOG:-the log}, so the step stopped before the tests ran."
  exit 0
fi

# Prints "<name><tab><first message line>" for each failed test. A failed test's line is two spaces, "Failed",
# the name and the time in square brackets.
FAILED="$(awk '
  function flush() { if (name != "") print name "\t" message; name = ""; message = "" }
  /^  Failed .* \[[^][]*\]\r?$/ { flush(); name = $0; sub(/^  Failed /, "", name); sub(/ \[[^][]*\]\r?$/, "", name); next }
  name != "" && /^  Error Message:/ { wanted = 1; next }
  name != "" && wanted { message = $0; sub(/^[ \t]+/, "", message); wanted = 0 }
  END { flush() }
' "$LOG" | escape)"

if [[ -z "$FAILED" ]]; then
  echo "${STOPPED}$(grep -v '^[[:space:]]*$' "$LOG" | tail -n 6 | cut -c1-300 | escape | tr '\n' ' ')"
  exit 0
fi

printf '%s\n' "$FAILED" | awk -F '\t' '
  { name[NR] = $1; message[NR] = substr($2, 1, 300) }
  END {
    shown = NR > 10 ? 9 : NR
    for (i = 1; i <= shown; i++) print "::error title=Failed test::" name[i] (message[i] == "" ? "" : ": " message[i])
    if (NR > shown) {
      line = name[shown + 1]
      for (i = shown + 2; i <= NR; i++) line = line "; " name[i]
      print "::error title=" (NR - shown) " more failed tests::" line
    }
  }'
