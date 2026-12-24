# TechieRag — Development Metrics

<!-- Written by .tfcore/tasks/metrics-report.md (`*metrics`). Regenerated on demand,
     never hand-edited. Source: docs/metrics/*.jsonl (append-only) — schema at
     .tfcore/telemetry/SCHEMA.md. Figures come from `tf-metrics.sh --report .` and
     `--report .` (run 2026-12-24, inside the triage-and-fix run for REQ-FN-072) and are not recomputed by hand.
     No combined first-pass rate, gate distribution, escape rate, miss rate, or
     cost-per-miss across live/backfilled, across project_type, across attribution
     confidence, or across cost attribution. -->

**Snapshot as of 2026-12-24** · schema v1 · stream counts, first-pass rate and escape rate refreshed inside the evening `triage-and-fix` run for REQ-FN-072 (CI run 51622599539); the other sections keep their 2026-11-28 figures

| Stream | Records |
|---|---|
| `runs.jsonl` | 170 runs |
| `gates.jsonl` | 1057 (0 backfilled) |
| `sessions.jsonl` | 33 sessions |
| `commits.jsonl` | 114 commits |
| `misses.jsonl` | 54 misses, 55 fix records |

**This repo is counted as two kinds of project.** `core-config.yaml` says `library`; ten records were written while it said `app`. The streams are never rewritten, so the two periods are reported in separate rows and never added together.

**Four runs are left out of every figure**, each named void by a later record: a `build-phase` of 2026-09-25 (start time guessed), a `fix-issues` of 2026-10-29 (superseded by its full record), a `metrics-report` of 2026-11-11 (written with the handoff's start time), and a `triage-and-fix` tail of 2026-11-13 06:41:41 (written by a fix close before this run's misses were logged; the close that followed carries the fix records). All stay on the stream.

## Since the last snapshot (2026-11-13)

- **2026-12-24 evening, REQ-FN-072, miss MISS-TechieRag-20261224-01.** The owner's merge to main published nothing: GitHub gave the Mac job no machine (run 51622599539). Logged as an escape (`spec`: the row never said what happens without a Mac). Fixed in the workflows and graded `Verified` by the chained verify. Discovery 1.1k output tokens, 0.1 min (the mark was set after the fix had started, so this understates it); fix 32.8k output tokens, measured.

- **2026-12-24, REQ-FN-072.** `triage-and-fix` added one row by owner request (new scope, not a miss): TechieRag.Media packed by a macOS job in both publishing workflows. REQ-FN-072 and REQ-FN-071 (its test now reads job by job) graded `Verified` by the chained verify. No miss logged.

- **2026-11-28, this run.** `triage-and-fix` logged three escapes, each a new row (`spec`): REQ-RAG-174 (Sevak TR-RAG-067, the built-in model's JSON call on the Mac), REQ-RAG-176 (Chatur TR-RAG-010, a tool call cut off at the output limit) and REQ-RAG-178 (Sevak TR-RAG-066, mail HTML and the UID after a move). All three were fixed and graded `Verified` by the chained verify. Discovery: REQ-RAG-176 15.9k output tokens, REQ-RAG-178 8.6k; REQ-RAG-174's window was not measurable. Fix: 14.3k output tokens each, apportioned 1/3.

## 1. First-pass rate (live records only)

| project_type | records | REQs scored | first-pass rate |
|---|---|---|---|
| `library` | 1047 | 157 | 87% |
| `app` (an earlier period of the same project) | 10 | 5 | 0% |

The two rows are periods of one project and are not combined. No backfilled records exist.

## 2. Gate catch distribution and escape rate (`gates.jsonl`)

| project_type | failures | caught by a gate | escaped | escape rate |
|---|---|---|---|---|
| `library` | 33 | 1 (acceptance) | 32 | 97% |
| `app` | 5 | 0 | 5 | 100% |

All but one failure on record here was found by a person or a later run rather than by a gate. The perf, assets and mockup-parity gates have not run on this data (a library has no screens); the test-users gate ran on 217 `library` records and caught 0, and on 3 `app` records (insufficient data, n=3).

## 3. Misses (`misses.jsonl`)

- **53 logged**: 3 open, 50 resolved, 0 won't-fix. Found by: owner 23, production 18, agent review 9, own smoke 2, gate 1. Found by a person: 77% (reported beside the escape rate above, never merged with it).
- **Classes:** unspecified gap 30 (57%), regression 11 (21%), spec contradiction 5 (9%), partial implementation 3 (6%), wrong behaviour 3 (6%), invented API 1 (2%).
- **Why it was missed** (39 of 53 assessed): missing checklist item 26 (67%), verify method too weak 13 (33%). 3 escapes carry no reason; complete them with `tf-emit.sh --amend <miss_id> why_missed <value>`.
- **Whose gap** (41 of 50 sorted): the app's spec 26 (63%), a weak check 14 (34%), the framework never said it 1 (2%). 3 misses predate the field.

**Attribution — linked records only (10 of 53; 43 excluded because no run record backs the phase they name).** By origin phase: build-phase 8, fix-issues 2. By origin model: claude-opus-5-5 7, claude-fable-5-1 3. This is observational, not causal: which model gets the harder work is not random.

**Discovery cost per miss:** 6,575 output tokens, 1.8 min (n=7 measured; 6 not measured; 40 predate the field). This run: REQ-RAG-176 cost 15.9k output tokens to find, REQ-RAG-178 8.6k; REQ-RAG-174's window was not measurable.

**Rework cost per miss (output tokens):**

| measured (`sole`) | apportioned (`shared`), equal division, not a measurement | unattributable |
|---|---|---|
| 69,957 per miss (n=6) | 44,506 per miss (n=30) | 13 records with no token window |

The morning run's three fixes are apportioned: 72.2k output tokens each (one third of the run). The second run's one fix, REQ-RAG-164, is measured on its own: 116.4k output tokens. No dollars are measured: Claude Code records carry no cost, and none is invented from a rate card.

## 4. Effort per phase (`runs.jsonl`)

Token figures cover only runs whose window was measured; fan-out only `tree`-scope runs. Phases differ in what they are, so a costlier phase is a fact about the phase, not a finding.

| phase | runs | wall clock | output tokens | share of output |
|---|---|---|---|---|
| build-phase | 22 | 16h03m | 3.3M | 29% |
| amend-docs | 20 | 4h38m | 2.5M | 22% |
| fix-issues | 27 | 9h09m | 1.9M | 16% |
| triage-and-fix | 16 | 2h31m | 1.0M | 9% |
| handoff-phase | 6 | 9h26m | 935.1k | 8% |
| day1-brownfield | 1 | 4h12m | 644.7k | 6% |
| verify-phase | 42 | 5h51m | 576.6k | 5% |
| other (metrics-report, devguide, log-miss, triage-issues, productguide, brainstorming, file-feedback, probes) | 19 | — | 0.6M | 5% |

Token windows: 79 `tree`, 63 `main`, 8 `none`, 3 absent.

**Poolable figures:** rework ratio 218% (fix-mode runs per build-phase run); median 2 rows per build-phase run; 12,971,823 tokens over 29 sessions; 14,674 tokens per Verified row; list price $1,266.36 over 139 priced runs (the published rate applied to measured tokens, a price, not a bill).

## 5. Estimate against actual

No estimates yet: run `*estimate-phase TechieRag` before a `*build-phase` to start this column.

## What is missing

- No phase has an estimate, so question 6 has nothing to compare.
- 40 of 48 misses cannot be attributed to a model, and 3 escapes lack a reason.
- The commit hook is installed on this clone (`commit_hook: true`).
