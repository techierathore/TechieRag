# TechieRag — Development Metrics

<!-- Written by .tfcore/tasks/metrics-report.md (`*metrics`). Regenerated on demand,
     never hand-edited. Source: docs/metrics/*.jsonl (append-only) — schema at
     .tfcore/telemetry/SCHEMA.md. Figures come from `tf-metrics.sh --report .` and
     `--phases .` (run 2026-12-26 15:0x IST, inside repair 1226-b's triage-and-fix run) and are not recomputed by hand.
     No combined first-pass rate, gate distribution, escape rate, miss rate, or
     cost-per-miss across live/backfilled, across project_type, across attribution
     confidence, or across cost attribution. -->

**Snapshot as of 2026-12-26** · schema v1 · every section refreshed inside repair 1226-b (`triage-and-fix`, 26 December, afternoon), except section 4's poolable price line, which keeps its 2026-11-28 figure

| Stream | Records |
|---|---|
| `runs.jsonl` | 187 runs |
| `gates.jsonl` | 1132 (0 backfilled) |
| `sessions.jsonl` | 35 sessions |
| `commits.jsonl` | 115 commits |
| `misses.jsonl` | 70 misses, 68 fix records |

**This repo is counted as two kinds of project.** `core-config.yaml` says `library`; ten records were written while it said `app`. The streams are never rewritten, so the two periods are reported in separate rows and never added together.

**Four runs are left out of every figure**, each named void by a later record: a `build-phase` of 2026-09-25 (start time guessed), a `fix-issues` of 2026-10-29 (superseded by its full record), a `metrics-report` of 2026-11-11 (written with the handoff's start time), and a `triage-and-fix` tail of 2026-11-13 06:41:41 (written by a fix close before this run's misses were logged; the close that followed carries the fix records). All stay on the stream.

## Since the last snapshot (2026-11-13)

- **2026-12-26 afternoon, repair 1226-b (the second reviewer's two faults in the probe app).** `triage-and-fix` logged two escapes on existing rows: MISS-TechieRag-20261226-04 REQ-FN-056 (launch settings read from the process environment; the launch folder accepted any `tests/.artifacts` on the disk) and -05 REQ-FN-057 (the Android script took its permissions from the environment). Sort: weak check. Both rows graded `Verified` on their tests by the chained verify; no app booted. Discovery reads 2.4k tokens and 0.0 min each, an understatement: the discovery mark was set after the reproduction (about 6 minutes). Fix: 89.1k output tokens each, apportioned 1/2.

- **2026-12-26 afternoon, repair job 1 (the owner's four faults in the project's own test tools).** `triage-and-fix` logged three escapes, each on an existing row: MISS-TechieRag-20261226-01 REQ-FN-056 (the probe wrote into the owner's Library and could fetch model files), -02 REQ-FN-055 (the build matrix deleted the probe's bin and obj), -03 REQ-RAG-182 (the cmake setting in swept storage, the CI value winning); REQ-FN-057 (the Android script used device and network unasked) reused the open MISS-TechieRag-20261113-05. Discovery 1.1k tokens each (measured); fix 45.0k tokens each, apportioned 1/4. All four rows graded `Verified` on their tests by two chained verifies (phase 2, phase 3), no app booted.

- **2026-12-25/26 overnight, five reported faults.** `triage-and-fix` logged five escapes found by the owner's apps, each on an existing row: MISS-TechieRag-20261225-07 REQ-RAG-060 (Sevak TR-RAG-068, Mac free memory), -08 REQ-RAG-008 (AstroLyfe TR-RAG-002, JSON schema on LM Studio), -09 REQ-FN-055 (AstroLyfe TR-RAG-003, untrimmed Catalyst Release link), -10 REQ-RAG-069 (Chatur TR-RAG-012, sign-in stand-in), -11 REQ-RAG-164 (TrStudio TR-RAG-007, unpriced call read as $0). All five were fixed and graded `Verified` by the chained verify. Discovery: 478 to 1.4k output tokens each; fix: 55.5k output tokens each, apportioned 1/5. Earlier on 25 December six more misses were logged (-01 to -06: REQ-FN-072, REQ-RAG-180, 183, 189, 190, 191); none has a fix record yet, and REQ-RAG-180, 183 and 191 keep a measured FAIL.

- **2026-12-24 evening, REQ-FN-072, miss MISS-TechieRag-20261224-01.** The owner's merge to main published nothing: GitHub gave the Mac job no machine (run 51622599539). Logged as an escape (`spec`: the row never said what happens without a Mac). Fixed in the workflows and graded `Verified` by the chained verify. Discovery 1.1k output tokens, 0.1 min (the mark was set after the fix had started, so this understates it); fix 32.8k output tokens, measured.

- **2026-12-24, REQ-FN-072.** `triage-and-fix` added one row by owner request (new scope, not a miss): TechieRag.Media packed by a macOS job in both publishing workflows. REQ-FN-072 and REQ-FN-071 (its test now reads job by job) graded `Verified` by the chained verify. No miss logged.

- **2026-11-28, this run.** `triage-and-fix` logged three escapes, each a new row (`spec`): REQ-RAG-174 (Sevak TR-RAG-067, the built-in model's JSON call on the Mac), REQ-RAG-176 (Chatur TR-RAG-010, a tool call cut off at the output limit) and REQ-RAG-178 (Sevak TR-RAG-066, mail HTML and the UID after a move). All three were fixed and graded `Verified` by the chained verify. Discovery: REQ-RAG-176 15.9k output tokens, REQ-RAG-178 8.6k; REQ-RAG-174's window was not measurable. Fix: 14.3k output tokens each, apportioned 1/3.

## 1. First-pass rate (live records only)

| project_type | records | REQs scored | first-pass rate |
|---|---|---|---|
| `library` | 1122 | 165 | 86% |
| `app` (an earlier period of the same project) | 10 | 5 | 0% |

The two rows are periods of one project and are not combined. No backfilled records exist.

## 2. Gate catch distribution and escape rate (`gates.jsonl`)

| project_type | failures | caught by a gate | escaped | escape rate |
|---|---|---|---|---|
| `library` | 47 | 4 (acceptance) | 43 | 91% |
| `app` | 5 | 0 | 5 | 100% |

Most failures on record here were found by a person or a later run rather than by a gate. The perf, assets and mockup-parity gates have not run on this data (a library has no screens); the test-users gate ran on 217 `library` records and caught 0, and on 3 `app` records (insufficient data, n=3).

## 3. Misses (`misses.jsonl`)

- **70 logged**: 6 open, 64 resolved, 0 won't-fix. Found by: owner 37, production 18, agent review 11, gate 2, own smoke 2. Found by a person: 79% (reported beside the escape rate above, never merged with it).
- **Classes:** unspecified gap 31 (44%), regression 21 (30%), partial implementation 7 (10%), spec contradiction 6 (9%), wrong behaviour 4 (6%), invented API 1 (1%).
- **Why it was missed** (53 of 70 assessed): verify method too weak 27 (51%), missing checklist item 26 (49%). 3 escapes carry no reason; complete them with `tf-emit.sh --amend <miss_id> why_missed <value>`.
- **Whose gap** (57 of 67 sorted): the app's spec 29 (51%), a weak check 27 (47%), the framework never said it 1 (2%). 3 misses predate the field.

**Attribution — linked records only (18 of 70; 52 excluded because no run record backs the phase they name).** By origin phase: build-phase 14, fix-issues 4. By origin model: claude-opus-5-5 14, claude-fable-5-1 3, claude-sonnet-5-6 1. This is observational, not causal: which model gets the harder work is not random.

**Discovery cost per miss:** 4,415 output tokens, 4.4 min (n=19 measured; 11 not measured; 40 predate the field). This run's two read 2.4k tokens and 0.0 min each, an understatement (mark set late).

**Rework cost per miss (output tokens):**

| measured (`sole`) | apportioned (`shared`), equal division, not a measurement | unattributable |
|---|---|---|
| 66,988 per miss (n=9) | 45,769 per miss (n=44) | 15 records with no token window |

This run's two fixes are apportioned: 89.1k output tokens each (half of the run's measured window). No dollars are measured: Claude Code records carry no cost, and none is invented from a rate card.

## 4. Effort per phase (`runs.jsonl`)

Token figures cover only runs whose window was measured; fan-out only `tree`-scope runs. Phases differ in what they are, so a costlier phase is a fact about the phase, not a finding.

| phase | runs | wall clock | output tokens | share of output |
|---|---|---|---|---|
| build-phase | 24 | 17h42m | 3.5M | 27% |
| amend-docs | 23 | 10h08m | 2.8M | 22% |
| fix-issues | 27 | 9h09m | 1.9M | 15% |
| triage-and-fix | 30 | 4h44m | 1.8M | 14% |
| handoff-phase | 6 | 9h26m | 935.1k | 7% |
| verify-phase | 56 | 7h55m | 679.4k | 5% |
| day1-brownfield | 1 | 4h12m | 644.7k | 5% |
| other (metrics-report, devguide, log-miss, triage-issues, productguide, brainstorming, file-feedback, probes) | 20 | — | 0.6M | 5% |

Token windows: 93 `tree`, 81 `main`, 10 `none`, 3 absent.

**Poolable figures:** rework ratio 262% (fix-mode runs per build-phase run); median 2.5 rows per build-phase run; 13,535,860 tokens over 35 sessions; 12,533 tokens per Verified row. The list price line ($1,266.36 over 139 priced runs, the published rate applied to measured tokens, a price, not a bill) is the 2026-11-28 figure, not refreshed.

## 5. Estimate against actual

No estimates yet: run `*estimate-phase TechieRag` before a `*build-phase` to start this column.

## What is missing

- No phase has an estimate, so question 6 has nothing to compare.
- 52 of 70 misses cannot be attributed to a model, and 3 escapes lack a reason.
- The commit hook is installed on this clone (`commit_hook: true`).
