---
project: TechieRag
last_updated: 2026-12-29
current_phase: Phase 3 of 3 (Consumer feedback from Sevak) · Build — 4 not built, 64 of 70 verified, 1 not applicable
last_verified_build: PASS
last_verified_date: 2026-12-29
---

# TechieRag — Status

## Where I am

Phase 3 of 3 (Consumer feedback from Sevak). TechieRag.Terminals: seven reviews repaired the same day: one approval check for all agent input; output read step by step, so key text is hidden however output arrives; reopened rows Verified again on the Mac mini. The repacked package passed 12 of 12 checks inside Mac Catalyst. REQ-FN-075 (Windows ConPTY) is written but not run. Local feed: nupkg/terminals, eighth preview (Decision 11). Nothing is committed.

## Next command to run

Claude Code:
```
/TechieFlow:agents:flow-master *build-phase TechieRag
```
OpenCode:
```
/flow-master *build-phase TechieRag
```
Why: 4 rows are not built yet: REQ-RAG-180, REQ-RAG-183, REQ-RAG-191, REQ-FN-075; working docs/TechieRag-P3-Checklist.md.

## Open requirements

| Status | Count |
|---|---|
| Not Started | 0 |
| In Progress | 1 |
| Implemented | 0 |
| Needs re-verify | 1 |
| Blocked | 1 |
| FAIL | 3 |

- [ ] REQ-FN-075 — Windows ConPTY behind the same interface, checked on the Windows laptop (In Progress)
- [ ] REQ-RAG-180 — A talking clip with one call, `MediaGenerator.GenerateVideoAsync(VideoRequest)` (FAIL)
- [ ] REQ-RAG-183 — The proof program writes a real picture and a real talking clip (FAIL)
- [ ] REQ-RAG-191 — A clip proven by its spoken words (FAIL)
- [ ] REQ-RAG-190 — Refusals before any download; H3 takes at most 9 pictures, 3 voices, 12 files (Needs re-verify)
- [ ] REQ-RAG-155 — Image generation for OpenAI, Gemini and Venice (Blocked)

## Known blockers

- The next command selects REQ-RAG-180, 183 and 191. The owner held these back on 29 December: wait for the owner.
- REQ-FN-075 needs the Windows laptop, which this run was not allowed to use.
- Phase 2: REQ-RAG-058 stays Implemented: verify refuses Verified while its ONNX test skips; the owner decides, since the 2026-10-04 ONNX evidence stands.
- Phase 2: REQ-RAG-196 to 200 (Windows, iPhone, iPad Air, Android, MacBook) are not run; only osx-arm64 and maccatalyst-arm64 libraries exist.
- REQ-RAG-190 is regraded in the next repair job.
- The end check holds on the probe's `~/Library/Preferences` file: Decision 12.
- An offline test launch has an empty model folder (Decision 13).
- `.gitignore` lines 85–87 and `TechieRag.Media.local.props` are the owner's to remove.
- Intermittent, cause not found: REQ-RAG-071; `DeletesWorkspaceAndMemberships` (failed once, passed alone).
- Version above tag v1.2.3: Decision 11.
- REQ-RAG-155 waits on OpenAI and Gemini keys.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-12-29 | owner-findings third repair | 64/70 Verified, 1 N/A; 3 of 3 reopened rows Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-29 | owner-findings fourth repair | 64/70 Verified, 1 N/A; 2 of 2 reopened rows Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-29 | owner-findings fifth repair | 64/70 Verified, 1 N/A; 2 of 2 reopened rows Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-29 | owner-findings sixth repair | 64/70 Verified, 1 N/A; 2 of 2 reopened rows Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-29 | owner-findings seventh repair | 64/70 Verified, 1 N/A; 1 of 1 reopened row Verified | docs/TechieRag-P3-Checklist.md#requirements-status |

## Library feedback summary

- OnnxRuntime: 1 open · 0 closed — docs/TechieRag-OnnxRuntime-Feedback.md
- OnnxRuntimeGenAI: 3 open · 0 closed — docs/TechieRag-OnnxRuntimeGenAI-Feedback.md
- TechieFlow: 6 open · 10 closed — docs/TechieRag-TechieFlow-Feedback.md

## Standards compliance

- Last check 2026-12-29: 0 findings, see the checklist Remarks.

## Deferred / future

- GGUF engine for Windows, Linux, Android and iOS.
- Terminal windows, chat wiring and approval screens: the Chatur and Sevak runs.
- Video editing (`IMediaEditor`) and Wan text-to-video: Architecture §3.3 roadmap.
- `TechieRag.Media` on Windows, Linux and Intel Macs.
- Reference pictures, FLUX.2 klein, silent shots, balance controls, small-file checks: Decisions 5 to 9.
- The core targets `net8.0`, out of support since 10 Nov 2026.
- Anthropic sends `budget_tokens` and `tool_choice` `any`, refused by Opus and Sonnet 5.5.
- The default Anthropic model `claude-sonnet-4-5-20250929` is marked deprecated.
- `*devguide TechieRag --update` for the media part, after the build.
