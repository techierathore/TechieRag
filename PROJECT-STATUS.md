---
project: TechieRag
last_updated: 2026-12-24
current_phase: Phase 3 of 3 (Consumer feedback from Sevak) · Release — handoff done, 50 of 51 verified, 1 not applicable
last_verified_build: PASS
last_verified_date: 2026-12-24
---

# TechieRag — Status

## Where I am

Phase 3 of 3 (Consumer feedback from Sevak). The owner's merge to main (CI run 51622599539) published nothing because GitHub gave the Mac job no machine. Fixed in the workflows (REQ-FN-072, Verified): the seven Ubuntu packages now publish without the Mac, a new workflow restarts a Mac job that got no machine (up to three tries), and the native build shows its progress on the run page. The Mac job passed on a clean copy here. Nothing is committed.

## Next command to run

Claude Code:
```
(owner) commit, then build and publish the package — its shipped documents are current; no agent command
```
OpenCode:
```
(owner) commit, then build and publish the package — its shipped documents are current; no agent command
```
Why: every row in this phase's scope is terminal and the shipped documents were brought up to date; working docs/TechieRag-P3-Checklist.md.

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

- The CI fix for run 51622599539 is proven only on this Mac; the next merge to main is the real check. `retry-mac-jobs.yml` works only once it is on main.
- One push to main still asks GitHub for three macos-26 machines at once (Media job, Probe iOS, Probe Mac Catalyst); the question is in `docs/TechieRag-Decision-Request.md`.
- REQ-RAG-044 (phase 2) fell to Needs re-verify: its live PostgreSQL tests skip on this Mac (no PostgreSQL, no Docker), so the new per-run test database (`TestDatabase`) has not yet run against a real server.
- Building `TechieRag.Media` locally needs cmake (`TECHIERAG_CMAKE`, the binary at `tests/.artifacts/tools/cmake-py/cmake/data/bin/cmake`).
- Values once set as environment variables for live tests must now go in `tests/verify/testsettings.Local.json` under `Live` (see the UsageGuide test users table).
- REQ-RAG-155 waits on OpenAI and Gemini keys in the live-test settings file.

## Verification log

Last five passes; older passes live in `docs/metrics/gates.jsonl`.

| Date | Phase | Result | Status table |
|---|---|---|---|
| 2026-11-28 | triage-and-fix + handoff + amend-docs | 43/44 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-24 | amend-docs | 43/50 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-24 | triage-and-fix | 49/50 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-24 | triage-and-fix | 50/51 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |
| 2026-12-24 | triage-and-fix | 50/51 Verified, 1 N/A | docs/TechieRag-P3-Checklist.md#requirements-status |

## Library feedback summary

- OnnxRuntime: 1 open · 0 closed — docs/TechieRag-OnnxRuntime-Feedback.md
- OnnxRuntimeGenAI: 3 open · 0 closed — docs/TechieRag-OnnxRuntimeGenAI-Feedback.md
- TechieFlow: 3 open · 10 closed — docs/TechieRag-TechieFlow-Feedback.md

## Standards compliance

- Last check 2026-12-24: 0 findings (database reach check and standards scan both PASS), see the checklist Remarks.

## Deferred / future

- `TechieRag.Media` on Windows, Linux and Intel Macs; a Mac Catalyst head consuming the package is untried.
- A first-picture clip (H3 FL2VA): 66 GB more, or a smaller GGUF form; see the 24 Dec delivery page.
- A voice sample under 2 seconds is refused only once the run starts.
- Cancelling a picture mid-run (no stop hook in the engine).
- The core targets `net8.0`, out of support since 10 Nov 2026.
- Anthropic still sends `budget_tokens` and `tool_choice` `any`, which Opus 5.5 and Sonnet 5.5 refuse.
- The default Anthropic model `claude-sonnet-4-5-20250929` is marked deprecated.
