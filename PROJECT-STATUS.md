---
project: TechieRag
last_updated: 2026-12-26
current_phase: Phase 3 of 3 (Consumer feedback from Sevak) · Build — 3 not built, 53 of 58 verified, 1 not applicable
last_verified_build: PASS
last_verified_date: 2026-12-26
---

# TechieRag — Status

## Where I am

Phase 3 of 3 (Consumer feedback from Sevak). Repair 1226-b done: the probe reads its launch settings from JSON files, never the environment, and its launch folder must sit in this project's own `tests/.artifacts`. REQ-FN-056 and REQ-FN-057 are Verified on their tests; no app was launched. REQ-RAG-180, 183 and 191 keep their measured FAIL; REQ-RAG-190 is Needs re-verify. Nothing is committed.

## Next command to run

Claude Code:
```
/TechieFlow:agents:flow-master *build-phase TechieRag
```
OpenCode:
```
/flow-master *build-phase TechieRag
```
Why: 3 rows are not built yet: REQ-RAG-180, REQ-RAG-183, REQ-RAG-191; working docs/TechieRag-P3-Checklist.md.

## Open requirements

| Status | Count |
|---|---|
| Not Started | 0 |
| In Progress | 0 |
| Implemented | 0 |
| Needs re-verify | 1 |
| Blocked | 1 |
| FAIL | 3 |

- [ ] REQ-RAG-180 — A talking clip with one call, `MediaGenerator.GenerateVideoAsync(VideoRequest)` (FAIL)
- [ ] REQ-RAG-183 — The proof program writes a real picture and a real talking clip (FAIL)
- [ ] REQ-RAG-191 — A clip proven by its spoken words (FAIL)
- [ ] REQ-RAG-190 — Refusals before any download; H3 takes at most 9 pictures, 3 voices, 12 files (Needs re-verify)
- [ ] REQ-RAG-155 — Image generation for OpenAI, Gemini and Venice (Blocked)

## Known blockers

- The next command selects REQ-RAG-180, 183 and 191, which the owner's plan gives to later repair jobs: wait.
- REQ-RAG-190 is regraded in the next repair job.
- The end check holds on the probe's `~/Library/Preferences` file: Decision 12.
- Probe press, top hit and timings unproved; MAUI files not compiled; `probe.yml` not run with the new settings: later simulator job.
- Scripts outside this repository that set `TECHIERAG_PROBE_*` no longer have any effect.
- An offline test launch has an empty model folder (Decision 13).
- `.gitignore` lines 85–87 and `TechieRag.Media.local.props` are the owner's to remove.
- Intermittent, cause not found: REQ-RAG-071 (passed 3 of 3 alone and in today's full run); `DeletesWorkspaceAndMemberships` (failed once, passed alone).
- Version above tag v1.2.3: Decision 11.
- REQ-RAG-155 waits on OpenAI and Gemini keys.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-12-26 | build-phase | 54/58 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-26 | triage-and-fix + handoff | 54/58 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-26 | triage-and-fix + handoff | 54/58 Verified, 1 N/A; 4 of 4 repaired rows Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-26 | amend-docs | 53/58 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-26 | triage-and-fix + handoff | 53/58 Verified, 1 N/A; phase 2: 2 of 2 repaired rows Verified | docs/TechieRag-P2-Checklist.md#requirements-status |

## Library feedback summary

- OnnxRuntime: 1 open · 0 closed — docs/TechieRag-OnnxRuntime-Feedback.md
- OnnxRuntimeGenAI: 3 open · 0 closed — docs/TechieRag-OnnxRuntimeGenAI-Feedback.md
- TechieFlow: 6 open · 10 closed — docs/TechieRag-TechieFlow-Feedback.md

## Standards compliance

- Last check 2026-12-26: 0 findings, see the checklist Remarks.

## Deferred / future

- Video editing (`IMediaEditor`, eight steps) and a Wan text-to-video implementation: Architecture §3.3 roadmap, decisions 2 and 3.
- `TechieRag.Media` on Windows, Linux and Intel Macs; a Mac Catalyst head consuming the package is untried.
- Reference pictures, FLUX.2 klein, silent first-to-last shots, balance controls, a file-status call: Decisions 5 to 9.
- The core targets `net8.0`, out of support since 10 Nov 2026.
- Anthropic sends `budget_tokens` and `tool_choice` `any`, refused by Opus and Sonnet 5.5.
- The default Anthropic model `claude-sonnet-4-5-20250929` is marked deprecated.
- `*devguide TechieRag --update` for the media part, after the build.
