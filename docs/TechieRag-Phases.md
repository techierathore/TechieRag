# TechieRag — Phases

| | |
|---|---|
| App | TechieRag |
| Kind | library |
| Size | Large |
| Date | 2026-09-24 |

## Phases

| Phase | Name | Screens | BRD range | Status |
|---|---|---|---|---|
| 1 | Shipped core library (v1.1 to v3) | Ingestion, Embedding providers, Vector stores, Semantic search, Configuration, Embedded package, LLM providers, RAG generation, Structured output, Agent loop, Conversation memory, Token tracking, Resilience, Fallback provider, Prompt templates, Autodistribution, Packaging, Sevak application (moved) | BRD-1 to BRD-82, BRD-216 to BRD-231 | done |
| 2 | Agents, separation, platforms, local model, streaming, sign-in, and the v3 library features harvested from the application ledger | Agents package, Packaging and quality follow-ups, Repository separation, Platform groundwork, Local model, Typed streaming, Subscription sign-in, Ingestion breadth, Data connectors, MCP tools, Flow orchestration, Workspaces and memory, Reranking, Provider breadth, Installed agent files | BRD-83 to BRD-173, BRD-282 to BRD-290 | building |
| 3 | Consumer feedback from Sevak | Workspace pinning and testing, Connector run results, Document replace on re-ingest, Tool registry, Storage defaults, Flow step names and model use, Local model fit check, Model routing, Local model lifetime, Local picture reading, PostgreSQL end to end, Host data skill, Image generation, Built-in model JSON, LLM streaming, Mail actions, Picture and video models, Terminal sessions, Local packages | BRD-174 to BRD-194, BRD-195 to BRD-202, BRD-203 to BRD-209, BRD-210 to BRD-213, BRD-214 to BRD-215, BRD-232 to BRD-234, BRD-235 to BRD-240, BRD-241 to BRD-241, BRD-242 to BRD-248, BRD-291 to BRD-291, BRD-292 to BRD-302, BRD-303 to BRD-306, BRD-307 to BRD-309 | planned |

Phase 1 is everything shipped and validated before 2026-09-03 (the items with ids 1 to 82, of which 62 to 73, 81 and 82 describe the application that moved to Sevak). Phase 2 holds the 2026-09-03 amendments (agents, repository separation), the 2026-09-24 amendments (four platforms, `TechieRag.Local`, typed streaming, subscription sign-in) and the library features built between July and September 2026 that were ledgered in the application's BRD and harvested on 2026-09-24. A "screen" in this library is a public surface: the builder methods, interface or package a developer reaches for.

Phase 3 (added 2026-10-06) holds the defects Sevak reported still unfixed when checked against the source that day. Adding them to phase 2 would have reopened a phase waiting for UAT and taken it past 100 items. On 2026-11-07 the owner added BRD-210 to BRD-213 (PostgreSQL end to end, the host-data skill, image generation): Sevak's assistant phases 4 and 5 consume them as packages, so they ship before Sevak's phase 4 build. On 2026-11-08 the owner added BRD-214 and BRD-215: openai-compatible and Azure OpenAI image routes. On 2026-11-13 BRD-216 to BRD-222 were added to phase 1, whose surfaces they change: the 1.1.10 fixes for Sevak TR-RAG-059 to TR-RAG-064 and AstroLyfe TR-RAG-001, whose rows (REQ-RAG-158 to REQ-RAG-164) sit in the phase-1 checklist. On 2026-11-19 BRD-223 to BRD-231 were added to phase 1 the same way: the 1.3.0 fixes for Sevak TR-RAG-065, Lekhak TR-RAG-011, TrStudio TR-RAG-002 to TR-RAG-006 and MyDiary TR-RAG-001 and TR-RAG-003 (REQ-RAG-165 to REQ-RAG-173). On 2026-12-24 the owner added BRD-235 to BRD-240 (picture and video models run by TechieRag itself, package `TechieRag.Media`), for TrStudio; phase 3 is open, and a new phase for six items is heavier than needed. On 2026-12-25 the owner added BRD-242 to BRD-248 (the package as one interface, `IMediaGenerator`, with an implementation per engine chosen by a factory, and a clip proven by its spoken words); video editing and a second family of video model wait in the Architecture's roadmap and on the decision page. On 2026-12-29 BRD-292 to BRD-302 followed (`TechieRag.Terminals`).
