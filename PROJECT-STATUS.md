---
project: TechieRag
last_updated: 2026-11-28
current_phase: Phase 3 of 3 (Consumer feedback from Sevak) · Verify — 1 row of phase 2 to verify
last_verified_build: PASS
last_verified_date: 2026-11-28
---

# TechieRag — Status

## Where I am

Phase 3 of 3 (Consumer feedback from Sevak). The 28 November feedback round is built and verified: REQ-RAG-174 (built-in model JSON on the Mac), REQ-RAG-176 (cut-off tool call reported) and REQ-RAG-178 (mail HTML, UID after a move), as BRD-232 to BRD-234. The shipped documents are current. TR-RAG-055 and TR-RAG-058 were already built; their replies name what is left. Nothing is committed.

## Next command to run

Claude Code:
```
/TechieFlow:agents:verifier *verify functional TechieRag --phase 2
```
OpenCode:
```
/flow-verifier *verify functional TechieRag --phase 2
```
Why: 1 rows of other phases are built and not verified — phase 2: 1 (REQ-FN-057); this phase alone would be: handoff done, 43 of 44 verified, 1 not applicable (every row in this phase's scope is terminal and the shipped documents were brought up to date); working docs/TechieRag-P3-Checklist.md.

## Open requirements

| Status | Count |
|---|---|
| Not Started | 0 |
| In Progress | 0 |
| Implemented | 0 |
| Needs re-verify | 0 |
| Blocked | 1 |

- [ ] REQ-RAG-155 — The library shall generate images: an `IImageGenerationProvider` with `GenerateImageAsync(prompt, size, options)` returning the image bytes, its media type and the usage, for OpenAI, Gemini and Venice, routed like the chat providers, with no key ever persisted; this re-scopes BRD-161 for images only *(Sevak feedback TR-RAG-058; Sevak BRD-127 and BRD-281; owner, 2026-11-07) (Blocked)

## Known blockers

- REQ-RAG-155 waits on OpenAI and Gemini keys in the live-test settings file; Venice passed live again on 2026-11-28.
- REQ-FN-057 (phase 2) stays Needs re-verify until a GitHub probe run passes; the iOS SDK pin has not run in CI yet.
- REQ-RAG-174 is proven with a stand-in, not on a Mac; the Windows live JSON test was skipped (1.0 GB free, 4.6 GB needed).
- No PostgreSQL is installed here and Docker was not started, so the PostgreSQL live tests did not run today.
- Sevak and TrStudio must add the `TechieRag.PgVector` package when they upgrade.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-11-14 | fix-issues | 40/42 Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-11-19 | fix-issues | 40/42 Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-11-19 | verify-phase | 40/42 Verified | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-11-19 | amend-docs | 40/41 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-11-28 | triage-and-fix + handoff + amend-docs | 43/44 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |

## Library feedback summary

- OnnxRuntime: 1 open · 0 closed — docs/TechieRag-OnnxRuntime-Feedback.md
- OnnxRuntimeGenAI: 3 open · 0 closed — docs/TechieRag-OnnxRuntimeGenAI-Feedback.md
- TechieFlow: 0 open · 10 closed — docs/TechieRag-TechieFlow-Feedback.md

## Standards compliance

- Last check 2026-11-28: 0 findings in the files the fix run wrote, see the checklist Remarks.

## Deferred / future

- The graphics-card picture model (Phi-4-multimodal), with a later engine upgrade (your decision 1, option C).
- A smaller multilingual embedded model for bulk ingest, if bge-m3-int8 (about 0.4 s a chunk) is still too slow for Sevak.
- The core still targets `net8.0`, which reached end of support on 10 Nov 2026, as did .NET 9.
- Anthropic still sends `budget_tokens` for thinking and `tool_choice` `any`; Opus 5.5 and Sonnet 5.5 refuse both.
- The default Anthropic model is still `claude-sonnet-4-5-20250929`, which the pricing page marks deprecated.
- Cache reads and writes are not priced by the token tracker.
