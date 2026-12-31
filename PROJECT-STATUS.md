---
project: TechieRag
last_updated: 2026-12-31
current_phase: Phase 3 of 3 (Consumer feedback from Sevak) · Build — 4 not built, 71 of 77 verified, 1 not applicable
last_verified_build: PASS
last_verified_date: 2026-12-31
---

# TechieRag — Status

## Where I am

Phase 3 of 3 (Consumer feedback from Sevak). An app can now use today's TechieRag without waiting for GitHub: `bash pack-local.sh` on the Mac mini makes all nine packages at `<next patch>-local.N` into `nupkg/local`, native files included. One run at a time, under a lock. The real packages, 1.3.1-local.1, are in `nupkg/local`. REQ-FN-082 to 084 are Verified; the outside test-app run for 084 was done and reported by the other session. Page: `tests/.artifacts/owner-findings-20261231-local-packages/index.html`. Nothing is committed.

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

- Not run, needs a window or a model: a shot inside a Catalyst app (REQ-RAG-202); live LM Studio; bge-m3 (absent, int8 stood in).
- `livetests.settings.json` was emptied on 30 December: put its keys back.
- Pgvector shared by two apps: Decision 14.
- GGUF library needs macOS 27.3 or newer.
- REQ-RAG-180, 183, 191: held back by the owner.
- REQ-FN-075 needs the Windows laptop.
- Phase 2: REQ-RAG-058 stays Implemented, the owner decides; REQ-RAG-196 to 200 not run.
- REQ-RAG-190: regraded next repair.
- Probe preferences file: Decision 12. Offline test launches: Decision 13.
- `.gitignore` lines 85–87 and `TechieRag.Media.local.props`: the owner's to remove.
- Intermittent: REQ-RAG-071; `DeletesWorkspaceAndMemberships`.
- Version above v1.2.3 and "1.3.0" in earlier text: Decision 11.
- REQ-RAG-155 waits on OpenAI and Gemini keys.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-12-30 | owner-findings, three corrections | 64/70 Verified, 1 N/A; 3 of 3 rechecked rows Verified, 1 of them in phase 2 | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-31 | owner-findings | 68/74 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-31 | owner-findings, check's corrections | 68/74 Verified, 1 N/A; 3 of 3 rechecked rows Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-31 | owner-findings, last three points | 68/74 Verified, 1 N/A; 1 of 1 rechecked row Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-31 | owner-findings, local packages and lock | 71/77 Verified, 1 N/A; 3 of 3 new rows Verified | docs/TechieRag-P3-Checklist.md#requirements-status |

## Library feedback summary

- OnnxRuntime: 1 open · 0 closed — docs/TechieRag-OnnxRuntime-Feedback.md
- OnnxRuntimeGenAI: 3 open · 0 closed — docs/TechieRag-OnnxRuntimeGenAI-Feedback.md
- TechieFlow: 6 open · 10 closed — docs/TechieRag-TechieFlow-Feedback.md

## Standards compliance

- Last check 2026-12-31: 0 findings, see the checklist Remarks.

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
