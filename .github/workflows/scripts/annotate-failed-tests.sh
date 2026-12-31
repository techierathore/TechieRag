#!/usr/bin/env bash
# Names the tests that failed on the run page, as error annotations, which can be read without signing in
# (the job's log cannot). Owner fault of 30 Dec 2026: run 52748593993 failed in "Run tests" and its page said
# only "Process completed with exit code 1".
#
#   annotate-failed-tests.sh <log>
#     <log>  what `dotnet test --verbosity normal` printed (the test step pipes it through tee)
#
# One annotation per failed test, holding its name and nothing else: anyone can read the page, and a test's message or
# a line of the log can carry a connection string or a password. A theory's arguments stand in its displayed name and
# can carry one too, so the name ends before them; each name is printed once, with the number of its cases that failed.
# GitHub shows at most ten error annotations of one step, so with more than ten names the tenth holds all the rest.
# A log without a failed test (the test host died) or no log at all gets one annotation that says only that. The reason
# is in the job's log and the result file. Always exits 0: the test step itself is what fails the job.
set -u
export LC_ALL=C
LOG="${1:-}"

# A failed test's line is two spaces, "Failed", the name and the time in square brackets. An annotation is one line,
# and % is written the way GitHub's commands ask for. Arguments start at the first "(" followed by a parameter's name
# and ":" (xUnit writes ??? for one without a name); a bracket that belongs to the name itself is not followed by that.
FAILED=""
if [[ -n "$LOG" && -f "$LOG" ]]; then
  FAILED="$(sed -n -E -e 's/\r$//' -e 's/^  Failed (.*) \[[^][]*\]$/\1/p' "$LOG" \
    | sed -E -e 's/\((\?\?\?|[^][() ,:"0-9][^][() ,:"]*):.*$//' -e 's/%/%25/g')"
fi

if [[ -z "$FAILED" ]]; then
  echo "::error title=No failed test named::The tests stopped without naming a failed test."
  exit 0
fi

printf '%s\n' "$FAILED" | awk '
  !($0 in cases) { name[++count] = $0 }
  { cases[$0]++ }
  function note(i) { return name[i] (cases[name[i]] > 1 ? " (" cases[name[i]] " cases failed)" : "") }
  END {
    shown = count > 10 ? 9 : count
    for (i = 1; i <= shown; i++) print "::error title=Failed test::" note(i)
    if (count > shown) {
      line = note(shown + 1)
      for (i = shown + 2; i <= count; i++) line = line "; " note(i)
      print "::error title=" (count - shown) " more failed tests::" line
    }
  }'
