# TechieFlow feedback — found while building TechieRag

| | |
|---|---|
| App | TechieRag |
| Upstream | TechieFlow |
| Updated | 2026-12-26 (TF-015 filed) · 2026-12-26 (TF-014 filed) · 2026-12-24 (TF-011 filed) |

## Summary

- 0 blockers, 3 majors, 13 minors, 0 nice-to-haves; 10 closed, 6 open
- Last consolidated: 2026-12-26

16 entries: 0 blocking now, 6 open (TF-011 to TF-016), 10 closed (TF-001 to TF-004 on 2026-10-06; TF-005 to TF-010 on 2026-11-08).

Nothing is blocked. TF-011 (the verify boot starting a Mac sample for a library) costs time only. TF-014 (a unit run stopped at its time limit reads as zero rows) is worked around by the project's own time limits. TF-015 (a library's own RAG rows sent to a builder that is not deployed here) costs one builder turn. TF-016 (a long symptom cut short before it reaches the builder) is worked around by handing the builder the full text.

## Entries

### TF-001 — the feedback-file reader marks an open entry "fixed" when an old reply line says "all others fixed" and a newer reply names a later entry

> ✅ **Closed 2026-10-06** — re-checked here: 2026-10-06: ran tf-feedback.sh Sevak on Sevak's real file (22 open, 15 fixed, 9 closed; TR-RAG-047 open) and on a copy with a dated reply block under 'Replies from TechieRag' naming TR-RAG-048: TR-RAG-048 read fixed since 2026-10-06 and TR-RAG-047 stayed open, so a new reply no longer sweeps earlier open entries.

- **Severity:** major
- **Blocks:** no — the reply for TR-RAG-048 was written inside the entry instead of under "Replies from TechieRag", and the work carried on.
- **Repro:** in `Sevak/docs/Sevak-TechieRag-Feedback.md`, the "Replies from TechieRag" section keeps an old summary verbatim that contains "All others fixed app-side". Add a reply block there naming `TR-RAG-048`, then run:
  ```text
  bash .tfcore/utils/tf-feedback.sh Sevak
  TR-RAG-047   fixed   …   (it is open; nothing replied to it)
  ```
- **Expected:** TR-RAG-047 stays open. Only entries a reply names, or entries covered by an "everything else is fixed" sentence in the same reply block, become fixed.
- **Actual:** `replied_fixed` in `tf_feedback.py` treats the whole "## Replies from …" section as one block. Its "all others fixed" rule then covers every entry up to the highest number mentioned anywhere in that section, so a new reply drags every earlier open entry with it. `tf-phase.sh start` in Sevak would then tell agents "never report TR-RAG-047 as open".
- **Encountered in:** `*triage-and-fix TechieRag` for Sevak TR-RAG-048, 2026-10-06.
- **Workaround:** the TR-RAG-048 reply lives in the entry (a status line at the top of the entry and a dated fix section at its end); no reply block names it.
- **Suggested fix:** split "## Replies from …" into its dated "### " blocks and apply the "all others fixed" rule within one block only, bounded by the ids that same block names. Also read the fix marker in the entry heading, not only in the first 2,500 characters of the body, and do not match it inside quoted or code text.

### TF-002 — a quoted "all others" sentence is still applied, and covers every id in its reply block

> ✅ **Closed 2026-10-06** — re-checked here: 2026-10-06: on a copy of Sevak's feedback file with the reply paragraph put back to quoting the July 'All others fixed app-side' line, the reader gave 23 fixed, 14 open, 9 closed; TR-RAG-010 and TR-RAG-043 read open and TR-RAG-001 fixed, the same as the reworded real file.

- **Severity:** minor
- **Blocks:** no — the reply was reworded so it no longer quotes the July line, and every entry then read correctly.
- **Repro:** add a dated block under "Replies from TechieRag" in `Sevak/docs/Sevak-TechieRag-Feedback.md` whose first paragraph names no id and quotes the old line in double quotes, followed by bullets that name ids, some still open:
  ```text
  Until now they read as settled only because of the July "All others fixed app-side" line.
  - TR-RAG-010 (one search per pinned document) ... still open.
  bash .tfcore/utils/tf-feedback.sh Sevak   ->  TR-RAG-010 fixed 2026-10-06 (and 12 more)
  ```
- **Expected:** a double-quoted phrase is never read as a mark, as the TF-001 resolution says (change 5).
- **Actual:** the blanket-sentence rule still matches inside the quotes. Because the paragraph names no id, it takes the highest id in the whole block, so every entry the block lists as still open read fixed.
- **Encountered in:** the TF-001 follow-up on 2026-10-06, re-checking 21 Sevak entries.
- **Workaround:** the paragraph now says "a blanket sentence in the July summary" without quoting it.
- **Suggested fix:** strip double-quoted phrases and code before testing for the blanket sentence too, not only before testing for the per-line fix words. Add the repro above as a regression case.

### TF-003 — the status facts say "handoff done" for a phase whose handoff never ran

> ✅ **Closed 2026-10-06** — re-checked here: 2026-10-06: ran tf-status-facts.sh TechieRag build-phase with phase 3 built and verified (11 of 11) and only phase 2's handoff on record: current_phase reads 'Handoff — 11 of 11 verified' and the next command is /TechieFlow:agents:flow-master *handoff-phase TechieRag, with the reason 'handoff has not run yet'.

- **Severity:** minor
- **Blocks:** no — PROJECT-STATUS copies the printed lines and states in "Where I am" and "Known blockers" that phase 3's handoff has not run; the work carried on.
- **Repro:** a Large library at phase 2 with `handoff-phase` run on 2026-10-04. Add phase 3, set `appPhase: 3`, build and verify all 11 rows, then:
  ```text
  bash .tfcore/utils/tf-status-facts.sh TechieRag build-phase
  current_phase: Phase 3 of 3 (…) · UAT — handoff done, 11 of 11 verified
  Next command: (owner) set current_phase to Released after UAT
  ```
- **Expected:** "build done, 11 of 11 verified", with the next command `*handoff-phase TechieRag`. The UsageGuide and DevGuide do not describe phase 3 yet.
- **Actual:** the handoff record of phase 2 counts for phase 3, so the facts skip the handoff and send the owner straight to UAT.
- **Encountered in:** `*build-phase TechieRag`, phase 3, 2026-10-06.
- **Workaround:** the status file names `*handoff-phase TechieRag` under "Known blockers".
- **Suggested fix:** count a handoff only when its run record names the current phase (or ran after the phase's checklist was created).

### TF-004 — the document-test step runs every test project at once, so a memory-heavy project makes another project's test fail falsely

> ✅ **Closed 2026-10-06** — re-checked here: 2026-10-06: tf-doc-tests.sh docs/TechieRag-AI-Reference.md ran only TechieRag.Tests (the project holding the 3 readers) and printed PASS; tf-build.sh test TechieRag.slnx ran the 3 test projects one after another: TechieRag.Tests PASS, TechieRag.Agents.Tests PASS, TechieRag.Local.Tests FAIL on its own (the known memory limit), so it no longer fails TechieRag.Tests.

- **Severity:** minor
- **Blocks:** no — the failing test was re-run alone, passed, and the run carried on.
- **Repro:** in TechieRag, on WSL with 7.8 GB, after a change to a document a test reads:
  ```text
  bash .tfcore/utils/tf-doc-tests.sh docs/TechieRag-AI-Reference.md
  FAIL ... TechieRag.Tests: Failed REQ-FN-006 SevakConsumesReleasedPackages
       System.IO.IOException : Cannot allocate memory : '/mnt/c/1MyCode/Sevak/tests/.artifacts/...'
  dotnet test tests/TechieRag.Tests --filter "DisplayName~REQ-FN-006"   ->  Passed 2 of 2
  ```
- **Expected:** each test project runs on its own and the results are merged, as `tf-verify-tests.sh --merge` already allows. A test that passes alone never reads as failed.
- **Actual:** `tf-doc-tests.sh` calls `tf-build.sh test` on the whole solution. All three test projects run together, and the local-model project takes most of the memory while TechieRag.Tests is still walking folders. Seen twice on 2026-10-06; both times the test passed alone.
- **Encountered in:** the status gate of `*build-phase` and `*fix-issues TechieRag`, 2026-10-06.
- **Workaround:** the failing test was re-run alone, and the report says the failure was memory, not code.
- **Suggested fix:** in `tf-doc-tests.sh` (and `tf-build.sh test` when the target is a solution), run each test project in turn and merge the results.

### TF-005 — a new triage row takes an id that another phase's checklist already uses

> ✅ **Closed 2026-11-08** — re-checked here: 2026-11-08: next_id from tf-checklist-edit.py, called read-only on the P3 checklist (no FN rows), returned REQ-FN-072, one past the highest FN id across every checklist (REQ-FN-071); the no-FN-rows default prefix rule is in tf-triage.py

- **Severity:** minor
- **Blocks:** no — the row was renumbered by hand to REQ-RAG-128 and the run carried on.
- **Repro:** in TechieRag (phase 3, whose checklist has no REQ-FN rows; phase 1's checklist has REQ-FN-001):
  ```text
  bash .tfcore/utils/tf-triage.sh TechieRag new "<title>" "<acceptance>" --section "Model routing"
  REQ-FN-001: new Not Started row — …
  ```
- **Expected:** the next free id across every phase's checklist (and the telemetry streams), so an id names one row.
- **Actual:** `add_row` counts only the current checklist, so it gives REQ-FN-001 again. The miss `MISS-TechieRag-20261009-01` and its escaped gate record carry REQ-FN-001. `req_id` cannot be amended (SCHEMA §5.5.7), so those two records will always name the wrong row. (Leaving out `--prefix RAG`, the default `FN`, was this run's mistake, not the script's.)
- **Encountered in:** `*triage-and-fix TechieRag` for Chatur TR-RAG-006, 2026-10-09.
- **Workaround:** the checklist row and BRD were renamed to REQ-RAG-128. The miss is closed by its `miss_id`.
- **Suggested fix:** take the highest id with that prefix across `docs/{App}-Checklist.md` and every `docs/{App}-P*-Checklist.md`. On a project whose rows all use one prefix (here `RAG`), default to that prefix or refuse without `--prefix`.

### TF-006 — the verify boot picks a native MAUI sample as the Windows head and waits 300 s for a DevTools port it can never open

> ✅ **Closed 2026-11-08** — re-checked here: 2026-11-08: tf-verify-boot.sh start returned at once with NONE head=windows kind=no-webview (samples/TechieRag.Probe has no BlazorWebView) in three verify runs; no 300 s wait

- **Severity:** minor
- **Blocks:** no — every row here has no screen, so the verdict graded them by their tests. All 15 passed.
- **Repro:** in TechieRag, `samples/TechieRag.Probe` is a plain MAUI app (no `AddMauiBlazorWebView`, no `BlazorWebView`):
  ```text
  bash .tfcore/utils/tf-verify-boot.sh start
  NONE head=windows kind=host reason=the app's DevTools port never answered on localhost 172.18.144.1:9223 within 300 s
  ```
  The probe started and showed its window ("TechieRag Probe", responding), and no `msedgewebview2` process belonged to it. Ran three times, about 15 minutes in all.
- **Expected:** the `windows` head is chosen only for a Blazor Hybrid project. A plain MAUI head is skipped or reported at once with "no web view, not drivable over CDP". On a library whose rows have no screen, the boot is skipped.
- **Actual:** any project with `UseMaui` and a `net*-windows` target is chosen. The script waits the full 300 s, and the second try also hits "Only one usage of each socket address" from the relay left by the first.
- **Encountered in:** `*triage-and-fix TechieRag`, the verify step, 2026-10-09. The 2026-10-08 ledger says the same head booted, which this run could not reproduce.
- **Workaround:** none needed. The verdict graded the rows by their tests, and the report says the app was not booted.
- **Suggested fix:** check for `AddMauiBlazorWebView` or a `BlazorWebView` in the project before choosing `windows`. Stop the relay on a failed start.

### TF-007 — the Stop hook tells you to run a BRD-status command that does nothing for another phase

> ✅ **Closed 2026-11-08** — re-checked here: 2026-11-08: read guard-status-html.sh section 3; a docs/<App>-P<n>-Checklist.md stem now gives 'tf-brd-status.sh <App> --phase <n>'. Re-checked by reading the code, not by ending a turn on a phase-2 change

- **Severity:** minor
- **Blocks:** no — `tf-brd-status.sh TechieRag --phase 2` worked, and the gate passed.
- **Repro:** in a Large project, change a phase-2 checklist while `appPhase` is 3 (here a `tf-triage.sh note` on REQ-RAG-110), then end the turn. `guard-status-html.sh` says:
  ```text
  docs/TechieRag-P2-BRD.md is older than docs/TechieRag-P2-Checklist.md. Run: bash .tfcore/utils/tf-brd-status.sh TechieRag-P2
  ```
  Running that prints `docs/TechieRag-P2-P3-Checklist.md does not exist yet; nothing to do`.
- **Expected:** the hook prints `bash .tfcore/utils/tf-brd-status.sh TechieRag --phase 2`.
- **Actual:** it passes the file stem `TechieRag-P2` as the app name. The script then adds `-P3-` from `appPhase` and finds no file.
- **Encountered in:** the follow-up `*fix-issues` run after `*triage-and-fix TechieRag`, 2026-10-11.
- **Workaround:** run `tf-brd-status.sh <App> --phase N` by hand.
- **Suggested fix:** in `guard-status-html.sh`, split `<App>-P<n>` into the app name and `--phase <n>` when it builds the command.
- **Seen again 2026-10-15:** same message after a `tf-triage.sh note` on REQ-FN-057 (P2 checklist) in `*fix-issues TechieRag`; same workaround worked.

### TF-008 — a new triage row takes an id that tests and source already carry, though no checklist row holds it

> ✅ **Closed 2026-11-08** — re-checked here: 2026-11-08: next_id read-only with a source file carrying REQ-RAG-158 returned REQ-RAG-159, so an id the tests already carry is skipped

- **Status:** fixed upstream 2026-10-29, ships in TechieFlow v1.2.2; not yet re-checked here.
- **Severity:** minor
- **Blocks:** no — the two rows were renumbered by hand to REQ-RAG-137 and REQ-RAG-138 and the run carried on.
- **Repro:** in TechieRag, where the 1.1.7 work for Lekhak put `REQ-RAG-135` and `REQ-RAG-136` in xUnit DisplayNames (`tests/TechieRag.Tests/Llm/GenericRoutesAndVeniceTests.cs`) without adding checklist rows:
  ```text
  bash .tfcore/utils/tf-triage.sh TechieRag new "<title>" "<acceptance>" --prefix RAG --phase 3 --section "LLM streaming"
  REQ-RAG-135: new Not Started row — …
  ```
  Then `*verify REQ-RAG-135,REQ-RAG-136 --phase 3` graded both new rows PASS on the old Venice tests (`REQ-RAG-135 VeniceNonStreamedReplyReportsReasoningTokens`, `REQ-RAG-136 RequestTimeoutCancelsSlowProvider`), before the new rows' own tests were renamed.
- **Expected:** `new` takes the next id free in the checklists, the telemetry streams, and the test and source trees. Or the verifier refuses to grade a row whose id is carried by tests written before the row existed.
- **Actual:** `new` reads only the checklists and the telemetry, so it reused an id the tests already carried, and the verifier then passed the new rows on unrelated tests.
- **Encountered in:** `*fix-issues TechieRag` for Chatur TR-RAG-008 and TR-RAG-009, 2026-10-29.
- **Workaround:** the rows, their misses and gate records were renamed to REQ-RAG-137/138 within the same run, before any commit, and the wrong verify run's records were removed. The checklist still has no rows for the Lekhak work that uses REQ-RAG-135/136.
- **Suggested fix:** in `tf-triage.py` `new`, also scan `src/`, `source/` and `tests/` for `REQ-<prefix>-NNN` and start above the highest. In `tf-verify-tests.sh`, warn when a row's matching tests sit in files older than the row's "logged" date.
- **Reply (TechieFlow team, 2026-10-29):** Fixed both ways you suggested. **`tf-triage new`** now takes the next id past the highest one in the checklists, the telemetry streams, and the source and test files under `src/`, `source/`, `tests/` and `test/` (code files only; `bin/`, `obj/`, `node_modules/` and test results are skipped). **`tf-verify-tests`** warns when a row that triage logged (`logged from UAT <date>` in its Remark) has tests that carried its id before that day: a `WARN` line, `tests_older_than_row` in `tests.json`, and a ⚠ note in the row's Remark from the verdict. The day an id first appeared comes from the history (the first commit that added it under those folders), else from the files' dates. It warns; it does not fail the row. Regression case `tr_008`. Miss `MISS-TechieFlow-20261029-04`. **Measured here:** `new --prefix RAG` on phase 3 gives REQ-RAG-139 with the old and the new script alike, because the two rows are already renamed to 137 and 138; the new scan reads 552 files and adds about 1.3 s. **Check it here:** with a test named `REQ-RAG-140 …` and no row, `bash .tfcore/utils/tf-triage.sh TechieRag new "<title>" "<acceptance>" --prefix RAG --phase 3` gives REQ-RAG-141.

### TF-009 — the verifier writes Verified over a Blocked row when one test carrying its id passes

> ✅ **Closed 2026-11-08** — re-checked here: 2026-11-08 after update-framework.sh: tf-verify-verdict.sh --apply kept REQ-RAG-146 Blocked (verdict BLOCKED-HELD) although its tests passed, and kept REQ-RAG-155 Blocked; no hand correction needed

- **Status:** fixed upstream 2026-11-08, ships in TechieFlow v1.3.0; not yet re-checked here.
- **Severity:** major
- **Blocks:** no — the row was put back to Blocked by hand in the same run; the hook allows it, since only Verified is guarded.
- **Repro:** in TechieRag phase 3, REQ-RAG-146 was `Blocked` (its GPU-load half waits on an owner decision; its refusal half is built and has the test `REQ-RAG-146 GpuModelRefusedBeforeDownload`). Then:
  ```text
  bash .tfcore/utils/tf-verify-verdict.sh TechieRag --apply --started 2026-11-05T13:34:06Z
  | REQ-RAG-146 | PASS | - | Verified | test `REQ-RAG-146 GpuModelRefusedBeforeDownload` |
  ```
- **Expected:** a `Blocked` row stays `Blocked` (its passing test can go in the Remark), or the verdict asks for every clause of the acceptance line to have a test before it writes `Verified`.
- **Actual:** the row became `Verified 100%` on a test of one of its two clauses, and `tf-verify-emit.sh` wrote a PASS gate record for it.
- **Encountered in:** `*build-phase TechieRag`, the chained verify, 2026-11-05.
- **Workaround:** REQ-RAG-146 set back to `Blocked 50%` with a Remark naming the passing half; the gate record for that run still reads PASS.
- **Suggested fix:** in `tf-verify-verdict.sh`, never raise a row whose Status is `Blocked` above it; write the test result into its Remark instead.
- **Seen again 2026-11-08:** the same row, the same run shape (`*build-phase TechieRag`, chained verify, `--started 2026-11-07T20:36:57Z`); it was put back to `Blocked` by hand again. The same run also raised REQ-RAG-155 to `Verified` from stand-in tests while its three live tests were skipped; that row was held back by hand.
- **Reply (TechieFlow team, 2026-11-08):** Fixed both halves in `tf-verify-verdict.py`. **A `Blocked` row stays `Blocked`.** When every check passes on a row that reads `Blocked`, the verdict is the new `BLOCKED-HELD`: the Status and % are left as they were, the Remark says `tests pass, still Blocked` and names the passing test, and no gate record is written. The tests measure the part that is built, never what the row waits on. **A row with a skipped test is not measured.** When some tests carrying a row's id passed and others were skipped, the row is `NOT-TESTED`, not `Verified`; the Remark names how many passed and skipped, the first skipped test and its reason. This is the Sevak TF-004 rule (a unit pass does not stand in for a skipped on-app test), now for every test. A row that already reads `Verified` with an earlier PASS on record keeps it, marked not re-measured (Chatur TF-017); without one it goes to `Needs re-verify`. Regression case `tr_009`; both halves fail against the v1.2.4 script. **Measured on the latest test results of every project:** 20 rows pass with a test skipped and will read `NOT-TESTED` at their next verify: TechieRag 11 (REQ-RAG-155 among them), Chatur 6, AstroLyfe 2, Lekhak 1. **Check it here:** the next chained verify leaves REQ-RAG-146 at `Blocked` with no PASS gate record, and REQ-RAG-155 at `NOT-TESTED` while its live tests skip.

### TF-010 — the verifier cannot run one memory-heavy test on its own, so a row whose test fits only alone is never measured

> ✅ **Closed 2026-11-08** — re-checked here: 2026-11-08 after update-framework.sh: tf-verify-tests.sh --filter "DisplayName~REQ-RAG-150" ran the calendar test alone (1 passed), merged as a part; REQ-RAG-150 graded PASS and Verified. Same for REQ-RAG-145 and REQ-RAG-149

- **Status:** fixed upstream 2026-11-08, ships in TechieFlow v1.3.0; not yet re-checked here.
- **Severity:** minor
- **Blocks:** no — the row stays `Implemented`, and the standalone pass is written in its Remark.
- **Repro:** TechieRag REQ-RAG-150's only test, `REQ-RAG-150 LiveCalendarPageTitlesAndTimes`, loads a 4.7 GB local picture model. `tf-verify-tests.sh --no-browser --target tests/TechieRag.Local.Tests/TechieRag.Local.Tests.csproj` runs the whole project, and the test skips itself for memory (3.0 GB free). Run alone, it passes:
  ```text
  bash .tfcore/utils/tf-build.sh test tests/TechieRag.Local.Tests/TechieRag.Local.Tests.csproj -- --filter "DisplayName~REQ-RAG-150"
  Passed!  - Failed: 0, Passed: 1, Skipped: 0, Total: 1, Duration: 5 m 17 s
  ```
- **Expected:** `tf-verify-tests.sh` takes a test filter (for example `--filter "DisplayName~REQ-RAG-150"` passed to `dotnet test`), so the run can grade that row from a part file merged with `--merge`.
- **Actual:** no filter option exists; `tf-status-facts.sh` then names the row as "cannot be measured here" for the owner.
- **Encountered in:** `*build-phase TechieRag`, the chained verify, 2026-11-08.
- **Workaround:** none in the ledger; the standalone pass is recorded in the checklist Remark.
- **Suggested fix:** pass `--filter <expr>` through to the unit `tf-build.sh test` call and write the result as a normal part file.
- **Reply (TechieFlow team, 2026-11-08):** Done as you suggested. `tf-verify-tests.sh --filter "<dotnet test filter>"` passes the filter to `dotnet test` through `tf-build.sh test`, runs no browser tests, and writes `tests/.artifacts/verify/tests-filter-<filter>.json`. Merged with the full run, a test run alone stands over its earlier skip, so the row is graded normally. `--filter` with `--no-unit` or `--shard` is refused. verify-phase.md step 5 names it. Regression case `tr_010`; it fails against the v1.2.4 script. **Check it here:** `bash .tfcore/utils/tf-verify-tests.sh --filter "DisplayName~REQ-RAG-150" --target tests/TechieRag.Local.Tests/TechieRag.Local.Tests.csproj`, then `bash .tfcore/utils/tf-verify-tests.sh --merge tests/.artifacts/verify/tests.json tests/.artifacts/verify/tests-filter-DisplayName-REQ-RAG-150.json`; the verdict then grades REQ-RAG-150 from its passing run.

### TF-011 — the verify boot starts the library's Mac Catalyst sample on every phase and waits 30 s for a window, though the library's rows are all graded by test

- **Severity:** minor
- **Blocks:** no — the boot prints `NONE kind=host`, the verdict grades every row by its tests, and the run carried on.
- **Repro:** in TechieRag (`metrics.project_type: library`, every row "No screen resolved"), run `bash .tfcore/utils/tf-verify-boot.sh start`:
  ```text
  NONE head=maccatalyst kind=host reason=the app started but its first screen was not reached: the app has no window of its own on view after 30 s
  ```
  It builds and starts `samples/TechieRag.Probe` (net10.0-maccatalyst) first, once per phase with `--phase all`.
- **Expected:** for a library whose rows resolve no screen, the boot says it has nothing to boot (or boots nothing) and spends no build or wait.
- **Actual:** a Mac Catalyst build plus a 30-second wait per phase, three times in one `--phase all`, and a `kind=host` line that reads like a machine fault.
- **Encountered in:** `*triage-and-fix TechieRag`, the chained `*verify functional TechieRag --phase all`, 2026-12-24.
- **Workaround:** none needed; the boot was started and stopped as the task says, and the verdict was read as normal.
- **Suggested fix:** when `list.json` names no screen to drive, `tf-verify-boot.sh start` prints `NONE kind=no-screens` without building a head.

## Replies from TechieFlow

<!-- The upstream team's answers, newest block first. Left in full: this is the record. -->

### Resolution status (TechieFlow team, 2026-11-08)

Ships in **TechieFlow v1.3.0**, the next release after v1.2.4. Already in this project's `.tfcore/` through the framework update of 2026-11-08, run after the build finished.

| ID | Fix | Check it here |
|---|---|---|
| TF-009 | Fixed upstream. The reply is under the entry. | the next chained verify leaves REQ-RAG-146 `Blocked` with no PASS gate record, and REQ-RAG-155 `NOT-TESTED` while its live tests skip. |
| TF-010 | Fixed upstream. The reply is under the entry. | `tf-verify-tests.sh --filter "DisplayName~REQ-RAG-150" --target tests/TechieRag.Local.Tests/TechieRag.Local.Tests.csproj`, then `--merge` the part into tests.json. |

### Resolution status (TechieFlow team, 2026-10-29)

Ships in **TechieFlow v1.2.2**, the next release after v1.2.1. Already in this project's `.tfcore/` through the framework update.

| ID | Fix | Check it here |
|---|---|---|
| TF-008 | Fixed upstream. The reply is under the entry. | with a test named `REQ-RAG-140 …` and no row, `bash .tfcore/utils/tf-triage.sh TechieRag new "<title>" "<acceptance>" --prefix RAG --phase 3` gives REQ-RAG-141. |

### Resolution status (TechieFlow team, 2026-10-18)

All three fixes ship in **TechieFlow v1.2.0**. They are already in this project's `.tfcore/` through the framework update.

| ID | Fix | Check it here |
|---|---|---|
| TF-005 | Fixed upstream, both parts. (1) `tf-triage.sh new` takes the next free id across every checklist of the app (this part shipped with Chatur's TF-011 on 2026-10-14) and now also across `docs/metrics/gates.jsonl`, `misses.jsonl` and `runs.jsonl`, so an id a record still carries after its row was renamed is never handed out again. (2) Without `--prefix`, a checklist with no REQ-FN row takes the one prefix it uses and says so (`note: every row of docs/TechieRag-P3-Checklist.md is REQ-RAG-…`). A checklist with several prefixes and no FN row is refused with `name the prefix: --prefix …`. A checklist with FN rows keeps FN as before. Regression case `tr_005` fails both checks against the scripts you had and passes now. | After the framework update, a `tf-triage.sh TechieRag new "<title>" "<acceptance>"` with no `--prefix` on phase 3 gives the next free REQ-RAG id, never a second REQ-FN-001. |
| TF-006 | Fixed upstream in `tf-verify-boot.sh`, as you suggested. A windows head now needs a web view: a `BlazorWebView` or `AddMauiBlazorWebView` in the project's code, or the `Microsoft.AspNetCore.Components.WebView.Maui` package. A Blazor Hybrid project is picked before a plain MAUI one. A plain MAUI app is refused at once with `NONE head=windows kind=no-webview … not drivable over CDP; its rows are graded by their tests`, instead of a 300 s wait. A start that times out now also stops the relay on the Windows side, which outlived its WSL parent and caused the second try's "Only one usage of each socket address". Regression case `tr_006` fails both checks against the script you had and passes now. | Proved on your repository: `bash .tfcore/utils/tf-verify-boot.sh start --dry-run` with your script printed `PICK head=windows project=samples/TechieRag.Probe/TechieRag.Probe.csproj`. The new one printed the `kind=no-webview` line in under a second. Lekhak's and Sevak's Blazor Hybrid heads are still picked. After the framework update, the verify in your next `*triage-and-fix` reports the app as not booted at once and grades the rows by their tests. |
| TF-007 | Fixed upstream; Lekhak filed the same fault as its TF-034. (1) `guard-status-html.sh` now prints `Run: bash .tfcore/utils/tf-brd-status.sh TechieRag --phase 2` for `docs/TechieRag-P2-BRD.md`. (2) `tf-brd-status.sh TechieRag-P2` also works: a name that carries the phase is read as the app and that phase. Regression case `lk_034` fails both checks against the scripts you had and passes now. | Proved on a copy of your `docs/`: `tf-brd-status.sh TechieRag-P2` with your script printed `docs/TechieRag-P2-P3-Checklist.md does not exist yet; nothing to do`. The new one printed `docs/TechieRag-P2-BRD.md Development status updated: 18 screens, 90 of 90 requirements verified, 1 not applicable`. After the framework update, the hook's command works as printed. |

### Resolution status (TechieFlow team, 2026-10-06, fourth reply)

| ID | Fix | Check it here |
|---|---|---|
| TF-004 | Fixed upstream in two scripts. (1) `tf-doc-tests.sh` now runs only the test projects that hold a file reading the changed document, each on its own, and merges their verdicts. A reader in no .NET test project, such as a browser spec, falls back to the solution run. (2) `tf-build.sh test` on a solution with more than one test project runs each test project on its own, through the same rungs. It merges the verdicts into one line naming one joined log: FAIL naming the projects that failed, else NOT-RUN naming those that could not run, else PASS. Each project's own line follows the verdict. A project counts as a test project when it references a test SDK (Microsoft.NET.Test.Sdk, xunit, NUnit, MSTest, TUnit) or says `IsTestProject`; a library is never run as a test. `TF_TEST_TOGETHER=1` keeps the old single run. `tf-verify-tests.sh` reads the joined log and the TRX reports as before. Regression case `tr_004` uses a stand-in `dotnet` that fails "Cannot allocate memory" when handed the whole solution: it fails against the scripts you had and passes now. Miss `MISS-TechieFlow-20261006-07`. | Proved on your repository. `bash .tfcore/utils/tf-doc-tests.sh docs/TechieRag-AI-Reference.md`: the three files that read it are all in TechieRag.Tests, so only that project ran. It printed `PASS … 1 test project(s) holding a reader, each run on its own` in 110 s, and the local-model project was not started. `bash .tfcore/utils/tf-build.sh test TechieRag.slnx` ran the three projects in turn in 193 s: TechieRag.Tests PASS, TechieRag.Agents.Tests PASS, TechieRag.Local.Tests FAIL. **That last one is this machine, not the split:** your own memory check refused the model, "phi-3-mini-4k-instruct needs about 4.6 GB of free memory, but only 3.0 GB is available", in REQ-RAG-057, 059, 063 and 065 among others. It now fails on its own and no longer takes TechieRag.Tests down with it. A suggestion for your test code, not the framework: when `LocalModelMemoryException` is thrown, skip the conformance test with that message instead of failing it, since a host short of memory is not a defect. To check: run those two commands here. |

### Resolution status (TechieFlow team, 2026-10-06, third reply)

| ID | Fix | Check it here |
|---|---|---|
| TF-003 | Fixed upstream in `tf-status-facts.py`. A handoff now counts only for the phase it ran in: a Verification log row naming handoff counts when its "Status table" cell names this phase's checklist (`<App>-Checklist.md` in phase 1, `<App>-P<n>-Checklist.md` from phase 2). An older row naming no checklist still counts in phase 1, where nothing else could be meant, and not in a later phase. No other script decides "handoff done". Regression case `tr_003` holds three cases: phase 2's handoff with phase 3 built (fails against the script you had), phase 3's own handoff, and an old phase-1 row with no checklist. Miss `MISS-TechieFlow-20261006-06`. | Proved on your repository. `bash .tfcore/utils/tf-status-facts.sh TechieRag build-phase` with your copy: `Phase 3 of 3 (Consumer feedback from Sevak) · UAT — handoff done, 11 of 11 verified`, next `(owner) set current_phase to Released after UAT`. New: `Phase 3 of 3 (Consumer feedback from Sevak) · Handoff — 11 of 11 verified`, next `*handoff-phase TechieRag`. Run on all 18 projects, only TechieRag's facts change. To check: run that command here; it prints the handoff line. The "Known blockers" note naming `*handoff-phase TechieRag` can go after the next status gate. |

### Resolution status (TechieFlow team, 2026-10-06, second reply)

| ID | Fix | Check it here |
|---|---|---|
| TF-002 | Fixed upstream in `tf_feedback.py`. In a reply, every mark is now tested on the text with fenced code, inline code and double-quoted phrases removed. That covers the "all others fixed" sentence, the fixed words and the open words. Ids are still read from the full text, since an id in backticks is still an id. A correction to the TF-001 reply: it said quoted text is never a mark, but that fix applied it to entry headings and bodies only, not to replies. That gap is what you hit. Regression case `tr_002` is your repro: a dated block whose first paragraph quotes the July line and names no id, then bullets listing entries still open and one fixed, plus a second block with an unquoted "Everything else is now fixed." that must still apply. It fails against the reader you had and passes now. Miss `MISS-TechieFlow-20261006-05`. | Proved on a copy of `Sevak/docs/Sevak-TechieRag-Feedback.md` with your paragraph put back to quoting the July line. Old reader: 36 fixed · 1 open, with TR-RAG-010 and 12 more read fixed. New: 23 fixed · 14 open, entry for entry the same as your reworded file reads today. Your real file reads the same with both readers, and so do the other 46 feedback files in the 18 projects. To check: put the quote back in that paragraph (`the July "All others fixed app-side" line`), then run `bash .tfcore/utils/tf-feedback.sh Sevak` in Sevak. TR-RAG-010 reads open. Either wording now works. |

### Resolution status (TechieFlow team, 2026-10-06)

| ID | Fix | Check it here |
|---|---|---|
| TF-001 | Fixed upstream in `tf_feedback.py`. This is the reader behind `tf-feedback.sh`, the self-check at `tf-phase.sh start`, and the status file's feedback lines. Five changes. (1) A "## Replies from …" section is split into its "### " blocks, and each is its own reply with its own date. (2) "All others fixed" covers only entries up to the highest id in its own line, and never the ids that line names, because those are the exceptions ("Open: TR-RAG-001 …; TR-RAG-002. All others fixed" fixes neither). A sentence that names no id still takes its block's ids, as before. (3) In a line that says both open and fixed, the fixed mark is read clause by clause (split at a sentence end, `;` and `·`). "1 OPEN: TR-RAG-001; 2 FIXED: TR-RAG-005" fixes 005 only. A "fixed" clause with no id answers the clause just before it ("TR-RAG-010: … Fixed in 1.1.2."). Shorthand names every id it covers: `TR-RAG-028/029/030`, `TR-RAG-031..034`, `TR-RAG-027…030`. (4) An entry's heading is read for its mark: "— **fixed upstream 2026-10-03**" is fixed, and "— ✅ **FIXED 2026-08-01**" or "✅ RESOLVED" is closed. (5) Code, inline code and double-quoted phrases are never read as a mark. Regression case `tr_001` fails 10 of 10 against the reader you had (it read every entry fixed) and passes now. Miss `MISS-TechieFlow-20261006-04`. | Proved on `Sevak/docs/Sevak-TechieRag-Feedback.md`, on a copy with a dated block naming TR-RAG-048 added under "Replies from TechieRag": TR-RAG-047 stays open and TR-RAG-048 reads fixed. **Know this before you look:** on Sevak's real file the counts change from 1 open · 38 fixed · 7 closed to 22 open · 15 fixed · 9 closed (TR-RAG-047 was already open). The 21 entries that went from fixed back to open (TR-RAG-001, 002, 009–016, 020–023, 026, 035, 036, 039, 040, 042, 043) have no fix written anywhere: not in their headings, their opening lines, or any reply. Only the July "All others fixed app-side" line had covered them. Five of them say **OPEN** in their own heading (020, 021, 022, 026, 035). TR-RAG-041 and 045 now read closed from the "✅ **FIXED**" in their headings. Across all 46 feedback files in the owner's 18 projects, nothing else changes except two `TR-001` entries whose headings say "✅ RESOLVED", which now read closed. To check: `bash .tfcore/utils/tf-feedback.sh Sevak` in Sevak. If any of those 20 is fixed in fact, write that in its entry or in a dated reply block naming it, and it will read fixed. You can move the TR-RAG-048 reply back under "Replies from TechieRag"; TR-RAG-047 stays open. |

### TF-012 — the Stop hook asks to remove the probe app's preferences file, and the run guard refuses the only way to remove it

- **Severity:** minor
- **Blocks:** no — the file holds one window position of the test app; the run finished and the file is named for the owner.
- **Repro:** in TechieRag, `tf-verify-boot.sh start` (it boots `samples/TechieRag.Probe`, net10.0-maccatalyst), then `stop`, then end the turn. `guard-status-html.sh` refuses: "LEFT outside /Users/techierathore/Library/Preferences/com.techierathore.techierag.probe.plist … Remove each (tf-resources.sh cleanup)". `tf-resources.sh cleanup` prints `0 removed, 0 already gone, 0 left`; `defaults delete com.techierathore.techierag.probe` is refused by `guard-run.sh` ("`defaults delete` changes this machine").
- **Expected:** the boot keeps the probe app's preferences inside the project, or its `stop` removes what it made, or `cleanup` removes it; no hook demands a step another hook forbids.
- **Actual:** the file stays (`NSWindow Frame MainSceneWindow` only); the Stop hook keeps refusing, and `forget` would record a removal that did not happen.
- **Encountered in:** `*triage-and-fix TechieRag` (TechieRag.Media package, REQ-FN-072), the chained `*verify`, 2026-12-24.
- **Workaround:** none taken; the file is left in place and named in the closing message.

### TF-013 — tf-ci-repro skips the step that sets the version, so every job that builds with `-p:Version=${{ steps.version.outputs.version }}` fails on an empty version

- **Severity:** minor
- **Blocks:** no — the fix was checked another way (the job's Build step run by hand on the repro's kept copy, with the version filled in); the run carried on.
- **Repro:** in TechieRag, `bash .tfcore/utils/tf-ci-repro.sh .github/workflows/publish-github-packages.yml --job build` (and `--job build-media`). It prints `skip 4 Determine version — uses ${{ github.ref }}, which this script cannot know here` (build-media: `skip 3 … ${{ needs.build.outputs.version }}`), then `FAIL … Build … error MSB4044: The "GetAssemblyVersion" task was not given a value for the required parameter "NuGetVersion"`.
- **Expected:** a skipped step's outputs get a stand-in (for a version, e.g. `1.0.0-ci-repro`, or a value named with a flag such as `--output version=1.0.0`), so the steps after it run as on the runner.
- **Actual:** the output expands to nothing, `-p:Version=` is empty, and the job fails at its Build step in 0-10 s. A job that passes on GitHub (run 51622599539, build job, success) reads FAIL here, so the repro cannot prove a fix to a workflow that versions its build.
- **Encountered in:** `*triage-and-fix TechieRag` (CI run 51622599539, REQ-FN-072), 2026-12-24.
- **Workaround:** none in the framework; the Build step was run by hand from `tests/.artifacts/tmp/media-step.sh` on the kept copy.

### TF-014 — the unit-test wrapper reports a run that its inner build limit stopped as a finished run with zero rows

- **Severity:** major
- **Blocks:** no — the limits are raised in this project's `core-config.yaml` (`timeLimits: build: 45, unitTests: 55`) and the run carried on.
- **Repro:** in TechieRag, `bash .tfcore/utils/tf-verify-tests.sh --no-browser --json-out tests/.artifacts/verify/tests-unit.json` with the default limits (build 20 min inside unitTests 25 min). The run holds one test that alone takes 15 min 46 s (it passes). At minute 20 the build wrapper is stopped, and the unit wrapper ends with exit 0 and prints:
  ```text
  rows with a test: 0 — 0 PASS, 0 FAIL, 0 NOT-TESTED (every clause skipped) JSON: tests/.artifacts/verify/tests-unit.json
  ```
- **Expected:** a run whose build or test step was stopped at its time limit ends with a non-zero exit and says "stopped at the build limit (20 min); no result", and the verdict counts no row as measured from it.
- **Actual:** exit 0 and a zero-row summary that reads like a finished run with nothing to grade; the stop line is only in `tests/.artifacts/verify/limits.txt`.
- **Encountered in:** `*build-phase TechieRag`, the chained verifier's unit run, 25–26 Dec 2026.
- **Workaround:** the two limits budgeted in `core-config.yaml` so the whole run fits; the result is read only when the wrapper's log shows every test project finished.
- **Suggested fix:** in `tf-verify-tests.sh`, treat exit 124 from the inner `tf-build.sh test` as a stopped run (exit 124, the STOPPED line in the summary, no JSON rows), and have the verdict refuse an empty result that follows a STOPPED line.

### TF-015 — the build list sends a library's own RAG rows to the `techierag` builder, whose persona is only deployed in apps that use the package

- **Severity:** minor
- **Blocks:** no — the cluster was sent again to the general builder with the same prompt and limits, and the run carried on.
- **Repro:** in the TechieRag repository itself, `bash .tfcore/utils/tf-build-list.sh TechieRag --phase 3 --prompts` with REQ-RAG-182 open prints `Cluster A [techierag]: REQ-RAG-182`. The `techierag` builder looks for `.claude/commands/techierag.md`, then `.claude/techierag.md`, then `.techierag/TechieRag-AI-Reference.md`, finds none, and stops at once without doing anything.
- **Expected:** in the library's own repository (`metrics.project_type: library` and the library is the app), `RAG` rows go to the general builder, or the persona lookup also accepts `docs/{App}-AI-Reference.md`.
- **Actual:** the builder stops, and one builder turn is lost on every RAG cluster.
- **Encountered in:** `*triage-and-fix TechieRag`, repair job 1, 26 Dec 2026.
- **Workaround:** the lead sends the RAG cluster again to the general builder, unchanged, naming `docs/TechieRag-AI-Reference.md` as the reference.
- **Suggested fix:** in `tf-build-list.py`, pick `builder` for the `RAG` prefix when the project is the TechieRag library itself, or let the `techierag` agent fall back to `docs/TechieRag-AI-Reference.md`.

### TF-016 — `tf-triage.sh demote` cuts a long symptom short in the Remarks cell, so the builder's Defect line loses the end of the fault

- **Severity:** minor
- **Blocks:** no — the lead gave the builder the reporter's full text beside the unchanged prompt, and the run carried on.
- **Repro:** `bash .tfcore/utils/tf-triage.sh TechieRag demote REQ-FN-056 "<a symptom of about 480 characters>" --phase 2`. The Remarks cell and the miss record's `what` end at about 300 characters with "…"; `tf-build-list.sh --prompts` then prints `Defect: … accepts the nearest tests/.artifacts…`, without the sentence naming the test that let it through.
- **Expected:** the builder's prompt carries the whole symptom: either the Remarks cell keeps it whole, or the build list reads the full text from the miss record.
- **Actual:** the end of the fault never reaches the builder; a brief that says "keep the full requirement text" for prompt generation cannot be met by the printed prompt alone.
- **Encountered in:** `*triage-and-fix TechieRag`, repair 1226-b, 26 Dec 2026.
- **Workaround:** pass the reporter's full words to the builder with its limits.
- **Suggested fix:** in `tf-triage.py`, keep the symptom whole in the Remarks cell (or write the full text to the miss record and have `tf-build-list.py` print that as the Defect line).
