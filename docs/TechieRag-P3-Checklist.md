# TechieRag — Checklist (phase 3)

| | |
|---|---|
| App | TechieRag |
| Size | Medium |
| Phase | 3 of 3 |

## Goal

Fix the Sevak-reported defects still open on 2026-10-06 (BRD-174 to BRD-184); each row names its Sevak feedback entry. Added later: BRD-185 to BRD-202 (fit check, routing, thinking text) and BRD-203 to BRD-209 (owner, 2026-11-05: local picture reading, REQ-RAG-145 to REQ-RAG-151) and BRD-210 to BRD-213 (owner, 2026-11-07: PostgreSQL end to end, the host-data skill, image generation, REQ-RAG-152 to REQ-RAG-155) and BRD-214 to BRD-215 (owner, 2026-11-08: openai-compatible and Azure OpenAI image routes, REQ-RAG-156 and REQ-RAG-157) and BRD-242 to BRD-248 (owner, 2026-12-25: media interface and factory, REQ-RAG-185 to REQ-RAG-191) and BRD-292 to BRD-302 (owner, 2026-12-29: terminal sessions, package `TechieRag.Terminals`, REQ-FN-073 to REQ-FN-081, REQ-NFR-008 and REQ-NFR-009). This checklist is the whole work list of this phase.

## Requirements Status

| ID | Requirement | Status | % | Remarks | Details |
|----|-------------|--------|---|---------|---------|
| REQ-RAG-114 | Pinned-document retrieval shall run one filtered search over all of a workspace's pinned documents instead of one search per document *(Sevak feedback TR-RAG-010)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-114", me` | [view](#d-req-rag-114) |
| REQ-RAG-115 | Pinned results shall follow the workspace's own rerank switch, and the API documentation shall state the rule *(Sevak feedback TR-RAG-011)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-115 PinnedResultsFollowWorkspaceRerankOn` | [view](#d-req-rag-115) |
| REQ-RAG-116 | A public `IWorkspaceManager` interface shall describe the workspace manager, `WorkspaceManager` shall implement it, and the library shall accept a stand-in through it, so a host can unit-test services built on workspaces *(Sevak feedback TR-RAG-013)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-116", me` | [view](#d-req-rag-116) |
| REQ-RAG-117 | A connector run that is cancelled or fails part-way shall still hand back the sync state and the per-item reasons gathered so far, so the next run resumes instead of starting over *(Sevak feedback TR-RAG-022, the part BRD-127 left open)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-117", me` | [view](#d-req-rag-117) |
| REQ-RAG-118 | Each item result shall say Failed or Skipped as a typed value, byte sizes in reasons shall be formatted the same on every machine, and the metadata builder connector ingestion uses shall be public *(Sevak feedback TR-RAG-023)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-118", me` | [view](#d-req-rag-118) |
| REQ-RAG-119 | Mail content nested past the parser's depth limit shall be reported in a new optional notes list on the parsed message, never dropped without notice; the list is an addition, so existing callers are unaffected *(Sevak feedback TR-RAG-035)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-119", me` | [view](#d-req-rag-119) |
| REQ-RAG-120 | Text ingestion shall take an optional caller key and replace the earlier document stored under that key; `IngestConnectorAsync` shall pass the connector's item id as the key *(Sevak feedback TR-RAG-026)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-120", me` | [view](#d-req-rag-120) |
| REQ-RAG-121 | Registering a tool name a second time shall replace its definition as well as its handler, so the tool list sent to the model holds each name once *(Sevak feedback TR-RAG-039)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-121", me` | [view](#d-req-rag-121) |
| REQ-RAG-122 | When an app gives no folder for a SQLite database, an existing `techierag.db` in the folder the app runs from shall be used, with a logged warning naming that folder. Otherwise the database shall be created in the per-user TechieRag folder the models use, under `data/<app name>/`. The location follows the models' override order (a folder set in code, then an environment variable, then the per-user default), and a public property returns it. Each app gets its own sub-folder, so two apps never share one database *(Sevak feedback TR-RAG-040; owner decision 2026-10-06: warn and keep existing files, never move them)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-122", me` | [view](#d-req-rag-122) |
| REQ-RAG-123 | `FlowNodeCatalog.CreateNode` shall take an optional step name, and its documentation shall say a host should set its own, localized name *(Sevak feedback TR-RAG-042)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-123 CreateNodeCarriesHostStepName` | [view](#d-req-rag-123) |
| REQ-RAG-124 | A flow definition shall say whether any of its steps calls a language model and list those steps *(Sevak feedback TR-RAG-043)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-124 FlowWithoutModelStepsAnswersNo` | [view](#d-req-rag-124) |
| REQ-RAG-125 | A host shall be able to check, before any download, whether a local model can run and fit on this device, and a load shall refuse a model that cannot fit before downloading it | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-125", me` | [d](#d-req-rag-125) |
| REQ-RAG-126 | The library shall list the models a connector or route serves, for LM Studio, Ollama and every OpenAI-compatible connector | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-126 PublicListingReachesGivenEndpoint` | [d](#d-req-rag-126) |
| REQ-RAG-127 | Creating a provider from a model name shall take an optional endpoint, so a local runtime on another machine needs no rebuilt route | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-127", me` | [d](#d-req-rag-127) |
| REQ-RAG-128 | The library shall choose a model for a piece of work: a small model reads the request and a list of candidate models (each with a tier, notes and cost) and returns one candidate's id and the reason, so a host can show and log the choice | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-128", me` | [d](#d-req-rag-128) |
| REQ-RAG-129 | Disposing a local model provider shall cancel or wait for the calls already inside it, free the native model only once none is left, and make every call that resumes afterwards throw ObjectDisposedException before it touches the model | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-129", me` | [d](#d-req-rag-129) |
| REQ-RAG-130 | The library shall take two generic routes, openai-compatible/<model> and anthropic-compatible/<model>, that reach any service at an endpoint the app gives (its Base URL or an @https:// suffix on the route), refuse with a clear message when no endpoint is given, and list models where the service offers /models | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-130", me` | [d](#d-req-rag-130) |
| REQ-RAG-131 | The library shall have a venice connector, so venice/<model> reaches https://api.venice.ai/api/v1 with Venice's own system prompt switched off | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-131", me` | [d](#d-req-rag-131) |
| REQ-RAG-132 | The connector catalog shall describe itself for app screens through one public method: per connector its display name, whether it needs a key, whether it needs an endpoint, local or hosted, default endpoint and one example route | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-132", me` | [d](#d-req-rag-132) |
| REQ-RAG-133 | The Anthropic provider shall keep the path of its endpoint, so an Anthropic-compatible service under a path is reached | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-133", me` | [d](#d-req-rag-133) |
| REQ-RAG-134 | A failed LLM call shall carry the provider's error text: status code, trimmed response body and the provider's own error message, in a typed exception that is still an HttpRequestException (Lekhak feedback TR-RAG-007) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-134", me` | [d](#d-req-rag-134) |
| REQ-RAG-137 | Streamed thinking text shall reach the host as its own event (Chatur feedback TR-RAG-008) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-137", me` | [d](#d-req-rag-137) |
| REQ-RAG-138 | A leading `<think>` block in the answer shall be split into the thinking stream (Chatur feedback TR-RAG-009) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-138", me` | [d](#d-req-rag-138) |
| REQ-RAG-139 | The Anthropic provider shall send extended-thinking blocks as thinking text, streamed and whole, and send them back on tool-using turns (owner request, 2026-10-29) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-139", me` | [d](#d-req-rag-139) |
| REQ-RAG-140 | The Gemini provider shall send thought parts as thinking text, streamed and whole, and report the thought token count (owner request, 2026-10-29) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-140", me` | [d](#d-req-rag-140) |
| REQ-RAG-141 | The Ollama provider shall send its thinking field, and a leading `<think>` block, as thinking text, streamed and whole (owner request, 2026-10-29) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-141", me` | [d](#d-req-rag-141) |
| REQ-RAG-142 | The local model provider shall split a leading `<think>` block out of the answer, streamed and whole (owner request, 2026-10-29) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-142", me` | [d](#d-req-rag-142) |
| REQ-RAG-143 | The ChatGPT subscription provider shall send its reasoning summary as thinking text, streamed and whole, with the reasoning token count (owner request, 2026-10-29) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-143", me` | [d](#d-req-rag-143) |
| REQ-RAG-144 | The AI reference shall name the providers that send thinking text and the ones that cannot, with the rules every provider keeps (owner request, 2026-10-29) | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-144", me` | [d](#d-req-rag-144) |
| REQ-RAG-145 | TechieRag.Local shall download, check and load a model that reads pictures from Hugging Face the same way it loads text models today (terms, fit check, fingerprint check, then load), with ONNX Runtime GenAI's multimodal processor. The catalogue shall name one that runs on a laptop CPU: Phi-3.5-vision-instruct, `microsoft/Phi-3.5-vision-instruct-onnx`, folder `cpu_and_mobile/cpu-int4-rtn-block-32-acc-level-4` (MIT, about 3.2 GB), pinned to one commit *(owner, added 2026-11-05)* | Verified | 100% | 2026-12-25 verify: not measured — 4 test(s) named REQ-RAG-145 passed and 1 skipped (`REQ-RAG-145 LiveVisionModelDownloadsAndLoads`: unit test skipped: REQ-RAG-145 LiveVisionModelDownloadsAndLo); a skipped test is part of the row's acceptance, so it is not measured until that test runs; Verified on 2026-11-08 stands, not re-measured | [view](#d-req-rag-145) |
| REQ-RAG-146 | On a machine with a GPU the catalogue shall name a GPU model that reads pictures: Phi-4-multimodal-instruct, `microsoft/Phi-4-multimodal-instruct-onnx`, folder `gpu/gpu-int4-rtn-block-32` (MIT, about 5.1 GB), pinned to one commit, loaded through an ONNX Runtime GenAI GPU runtime. Asking for it where no GPU runtime is present shall refuse before the download with a message saying so *(owner, added 2026-11-05; which GPU runtime is open, see the Decision Request)* | N/A | 0 | [REQ-RAG-146] 2026-11-19 owner, Decision Request decision 1, option C: the graphics-card load is deferred to a later engine upgrade. As built: the catalogue names the model and refuses it before any download with a message saying why; the laptop picture model ships | [view](#d-req-rag-146) |
| REQ-RAG-147 | The local provider shall implement `IMultimodalLlmProvider`: a chat turn with one or more `ChatImage` parts shall reach a model that reads pictures, in order with the text, and the answer comes back as text like any other chat *(owner, added 2026-11-05)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-147", me` | [view](#d-req-rag-147) |
| REQ-RAG-148 | The model catalogue shall say per model whether it reads pictures, for built-in models and for a model named by its Hugging Face repository (read from the model's own configuration), and `SupportsInput(Image)` shall give the same answer for the loaded model *(owner, added 2026-11-05)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-148", me` | [view](#d-req-rag-148) |
| REQ-RAG-149 | The DevGuide shall have one sample on the local provider: a picture in, text out, with the same `ChatImage` and `ChatContentPart` code a hosted provider takes *(owner, added 2026-11-05)* | Verified | 100% | 2026-12-25 verify: not measured — 1 test(s) named REQ-RAG-149 passed and 1 skipped (`REQ-RAG-149 LiveDevGuideSamplePictureInTextOut`: unit test skipped: REQ-RAG-149 LiveDevGuideSamplePictureInTe); a skipped test is part of the row's acceptance, so it is not measured until that test runs; Verified on 2026-11-08 stands, not re-measured | [view](#d-req-rag-149) |
| REQ-RAG-150 | A test with one fixed picture of a calendar page, kept in the test fixtures, shall send it to the local vision model and check that the text contains each meeting title and time on that page *(owner, added 2026-11-05)* | Verified | 100% | 2026-12-25 verify: not measured — every test named REQ-RAG-150 was skipped; Verified on 2026-11-08 stands, not re-measured; acceptance not measured (1 test(s) skipped, none ran) | [view](#d-req-rag-150) |
| REQ-RAG-151 | A local model that does not read pictures, given a chat turn with an image, shall throw a clear error naming the model before any inference; an image is never dropped without notice *(owner, added 2026-11-05; today the template formatter keeps only the text parts)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-151", me` | [view](#d-req-rag-151) |
| REQ-RAG-152 | The PostgreSQL path shall be proven end to end on a real PostgreSQL 18 with pgvector that the test harness starts in Docker: `UsePgVector` for the vectors and the PostgreSQL conversation and workspace stores in the same database, reached through one `UsePostgres(connectionString)` builder call, with `LivePgVectorStoreTests` (BRD-157) and live store tests run in CI, so a host can offer its users a server database of their own *(Sevak feedback TR-RAG-055; Sevak phase 4, BRD-182 to BRD-185; owner, 2026-11-07)* The live tests read their connection string from a settings file beside the tests (a git-ignored `livetests.settings.json` with a committed example), never from an environment variable (owner's rule, 2026-11-07; today `LivePostgresFactAttribute` reads `TechieRagTestPostgres`). | Verified | 100% | 2026-12-25 verify: not measured — 3 test(s) named REQ-RAG-152 passed and 4 skipped (`REQ-RAG-152 StoresStartingTogetherOnANewDatabaseAl`: unit test skipped: REQ-RAG-152 StoresStartingTogetherOnANewD); a skipped test is part of the row's acceptance, so it is not measured until that test runs; Verified on 2026-11-08 stands, not re-measured | [view](#d-req-rag-152) |
| REQ-RAG-153 | The library shall offer a host-data skill: a host registers its own entities (name, fields, and handlers to list, read, create, update and delete) and the agent gets one tool set for them, so a host's assistant can read and change the host's data in plain words *(Sevak feedback TR-RAG-056; Sevak BRD-203; owner, 2026-11-07)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-153 AskingForATaskRunsTheTaskCreateHandlerWithTheExt` | [view](#d-req-rag-153) |
| REQ-RAG-154 | Every change the host-data skill makes shall come back to the host as a typed change record (entity, id, before, after, the turn that caused it), and the skill shall reverse a record on request through the host's own handlers, so a host can show a card with Undo *(Sevak feedback TR-RAG-057; Sevak BRD-204; owner, 2026-11-07)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-154 UndoRestoresTheBeforeStateThroughTheHostHandler` | [view](#d-req-rag-154) |
| REQ-RAG-155 | The library shall generate images: an `IImageGenerationProvider` with `GenerateImageAsync(prompt, size, options)` returning the image bytes, its media type and the usage, for OpenAI, Gemini and Venice, routed like the chat providers, with no key ever persisted; this re-scopes BRD-161 for images only *(Sevak feedback TR-RAG-058; Sevak BRD-127 and BRD-281; owner, 2026-11-07)* | Blocked | 75% | 2026-12-25 verify: still Blocked; this run found not measured — 8 test(s) named REQ-RAG-155 passed and 3 skipped (`REQ-RAG-155 LiveVeniceReturnsAPngOfTheAskedSize`: unit test skipped: REQ-RAG-155 LiveVeniceReturnsAPngOfTheAsk); a skipped test is part of the row's acceptance, so it is not measured until that test runs | [view](#d-req-rag-155) |
| REQ-RAG-156 | Image generation shall take an `openai-compatible/<model>` route that reaches any service speaking OpenAI's image format at an endpoint the app gives (its Base URL or an `@https://` suffix on the route, as the chat route does), and refuse it with a clear message when no endpoint is given *(owner, 2026-11-08)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-156", me` | [view](#d-req-rag-156) |
| REQ-RAG-157 | Image generation shall take an `azure-openai/<deployment>` route to an Azure OpenAI resource: the resource endpoint is required, the key goes in the `api-key` header, and the library sets the `api-version` *(owner, 2026-11-08)* | Verified | 100% | 2026-12-25 verify: PASS — test `ShippedReferenceNamesPhaseThreeMember(row: "REQ-RAG-157", me` | [view](#d-req-rag-157) |
| REQ-RAG-174 | The built-in model shall answer a JSON call on a native build without guidance, whether the guidance error comes from SetGuidance or from making the generator (Sevak TR-RAG-067) | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-174 ReferenceDescribesGuidanceFallback` | [d](#d-req-rag-174) |
| REQ-RAG-176 | A tool call cut off at the output limit shall be reported to the caller: the stream's completed event and the agent loop's response say the limit was hit and carry the cut-off call, never run (Chatur TR-RAG-010) | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-176 ResponseSaysOutputLimitReached` | [d](#d-req-rag-176) |
| REQ-RAG-178 | A parsed mail message shall give its HTML part decoded, and a move or Trash shall report the UID the target folder gave the message when the server sends COPYUID (Sevak TR-RAG-066) | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-178 NoCopyUidLeavesNewUidNull` | [d](#d-req-rag-178) |
| REQ-RAG-179 | An app shall ask TechieRag for a picture with one call, `MediaGenerator.GeneratePictureAsync(PictureRequest)`, and get back a PNG file and progress, made in its own process by stable-diffusion.cpp *(owner, 2026-12-24)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-179 PictureLimitsAreChecked` | [view](#d-req-rag-179) |
| REQ-RAG-180 | An app shall ask TechieRag for a talking clip with one call, `MediaGenerator.GenerateVideoAsync(VideoRequest)`, giving a line of direction, the pictures of the people and their voice samples, and get back an MP4 with sound and progress, made in its own process by the MiniMax H3 engine *(owner, 2026-12-24)* | FAIL | 70% | 2026-12-26 verify: ⚠ acceptance — `unit test failed: REQ-RAG-180 TalkingClipSpeaksTheAskedLine`. [REQ-RAG-180] 2026-12-26 build-phase: the call writes the MP4 with sound; all six words heard with times; music after the last word (3.1–4.43 s) is in the engine's raw sound, before FFmpeg; waits on Decision 4 | [view](#d-req-rag-180) |
| REQ-RAG-181 | TechieRag shall download a media model's files from Hugging Face itself, into its own model folder (`<model root>/media/<model>`), signed in when a key is given, resumable, each file checked by size and SHA-256, and a file shared by two folders of the model fetched once *(owner, 2026-12-24)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-181 ModelFolderIsUnderTheModelRoot` 2026-12-26 triage: 2026-12-26 (TrStudio TR-RAG-011 check): Hugging Face gives a SHA-256 only for its large (LFS) files, so small files are checked by size alone (HuggingFaceDownloader.cs listing and check), and a file already in place is checked by size; the row says size and SHA-256 for each file. Put to the owner as… | [view](#d-req-rag-181) |
| REQ-RAG-182 | The picture and video engines shall be carried as source inside TechieRag and built into native libraries by the package's own build, never started as a separate program; their origin, version and licence shall be recorded in the Architecture *(owner, 2026-12-24)* | Verified | 100% | 2026-12-26 verify: PASS — test `REQ-RAG-182 PathCmakeUsedWhenNothingNamed` | [view](#d-req-rag-182) |
| REQ-RAG-183 | A small test program shall prove both calls on this Mac with real models: one picture from a small picture model, and one talking clip of the first speaking scene of reel-06, through TechieRag's public calls only *(owner, 2026-12-24)* | FAIL | 70% | 2026-12-26 verify: ⚠ acceptance — `unit test failed: REQ-RAG-183 ProofProgramClipSpeaksTheAskedLine`. [REQ-RAG-183] 2026-12-26 build-phase: the proof program writes a real PNG and the clip; the clip fails only on the same music after the last word; waits on Decision 4 | [view](#d-req-rag-183) |
| REQ-RAG-184 | A talking-clip run shall keep memory low by default: the H3 transformer read block by block from disk, one generation at a time per process, and a request refused before any download when it is not valid *(owner, 2026-12-24)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-184 InvalidVideoDownloadsNothing` | [view](#d-req-rag-184) |
| REQ-FN-072 | `TechieRag.Media` shall ship as a NuGet package with the other TechieRag packages, at the version the tag sets: a macOS (Apple Silicon) job in both publishing workflows builds its native libraries, packs them under `runtimes/osx-arm64/native` and publishes the package with the others, which stay on Ubuntu; a project that references the package gets the native files beside its program with no step of its own; the pack-time version check covers the package and refuses it without its native files *(owner, through Jarvis, 2026-12-24 10:05, for TrStudio; REQ-FN-072)* | Verified | 100% | 2026-12-30 verify: PASS — test `REQ-FN-072 PublishedPackageCountMatchesTheProjects` | [view](#d-req-fn-072) |
| REQ-RAG-185 | `TechieRag.Media` shall describe every media model through one interface, `IMediaGenerator`: one generator stands for one model and describes itself (its route, the kinds of input it takes, what it gives out: picture, video, sound; its limits, its platform, its files with their source and revision, its engine), and it has one call, `GenerateAsync(input, progress, cancellation)`. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-185 GeneratorsDescribeThemselves` | [view](#d-req-rag-185) |
| REQ-RAG-186 | Each kind of work shall have its own input type: a picture from text; a clip from text; a clip from a picture; a talking clip from pictures and voices. A later kind (first and last frame, video to video, sound as a guide) is a further input type and changes nothing in `IMediaGenerator`. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-186 VideoGeneratorTakesTalkingAndPictureClips` | [view](#d-req-rag-186) |
| REQ-RAG-187 | `MediaGeneratorFactory.CreateForModel(route, options)`, in the style of `ImageGenerationProviderFactory.CreateForModel`, shall return the implementation for a route; an app shall be able to register an implementation of its own; an unknown route shall be refused with the list of the known ones. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-187 UnknownRouteListsTheKnownOnes` | [view](#d-req-rag-187) |
| REQ-RAG-188 | Two implementations shall be made by moving today's code: one for the picture engine (stable-diffusion.cpp), one for the H3 engine. Each holds its own checks of its input; the frame grid and the low-memory choice belong to the H3 one. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-188 EachEngineChecksItsOwnInput` | [view](#d-req-rag-188) |
| REQ-RAG-189 | `MediaGenerator` shall stay as published: every public type, member, default and signature is kept, and its calls pass the work to the factory. Proven twice: by a comparison of the public surface with the published package, and by a small program built against the published package that runs unchanged with the new build. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* | Verified | 100% | 2026-12-25 verify: PASS — test `REQ-RAG-189 ProgramBuiltOnThePublishedPackageRunsUnchanged` 2026-12-26 triage: 2026-12-26: shipped compatibility unproven. The test packs the local source; no published TechieRag.Media package exists on this machine (NuGet cache holds techierag, .embedded, .local, .pgvector up to 1.2.2, no techierag.media), so the comparison with the published package cannot be made here, reading only; nothing was published and no feed was signed… | [view](#d-req-rag-189) |
| REQ-RAG-190 | A request shall be refused before any download, each with a message that names what is supported: a model the engine does not know; an input the model does not take; more reference files than the engine allows; a voice outside the allowed length; a platform that is not supported. The limits as the code holds them today, for H3: at most nine pictures, at most three voices and at most twelve reference files in total; each voice 2 to 15 seconds, and 15 seconds together *(limit amended 2026-12-26, owner's answer A to Decision 10)*. Today `GenerateVideoAsync` sends every model marked `TalkingVideo` to the H3 engine (`MediaGenerator.cs`, `ValidateVideo` and the call after it). Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* | Needs re-verify | 100% | [REQ-RAG-190] 2026-12-26 amend-docs: BRD-247 limit changed to nine pictures, three voices, twelve files in all (Decision 10 A); the refusals need verifying against the new text. Before: 2026-12-25 verify: PASS — test `REQ-RAG-190 VoiceOutsideTheAllowedLengthIsRefused(seconds: 4` | [view](#d-req-rag-190) |
| REQ-RAG-191 | A clip shall count as proven only when its spoken words are checked, through TechieRag's own `ISpeechToText`: a local implementation, an adapter for the speech check service on this machine and part of this work, whose address stands in the local test settings file. The result shows the line asked for beside the transcript, with times where the service gives them; sound that was not asked for (a tone, music) is checked apart from the words; missing times or disputed words are marked unresolved, never passed. The scene of 24 December is made again through the factory and checked so. A cancel during a picture run reaches the engine (today the bridge in `native/sd` drops the callback's answer), or the result says that the running step had to end first. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* | FAIL | 70% | 2026-12-26 verify: ⚠ acceptance — `unit test failed: REQ-RAG-191 FactoryRemakeOfTheSceneSpeaksTheAskedLine`. [REQ-RAG-191] 2026-12-26 build-phase: factory remake has six timed words, fails only on music 3.12–4.43 s, already in the engine's raw sound (decoder keeps silence silent); picture cancel proven; new MusicAfterTheWordsOf24DecemberFails keeps the old clip failing; waits on Decision 4 | [view](#d-req-rag-191) |
| REQ-RAG-201 | Before any download, TechieRag shall tell an app where a media model's files stand: for each required file its name, its size, whether it is present in the model folder and the bytes still needed, plus the total bytes still needed. Only the file list is fetched from Hugging Face, never a file's content. A file whose size matches is reported as present, which is not a verified check: the SHA-256 check stays in the download of BRD-237, unchanged. This is the file query that options A and B of Decision 9 share; how small files are checked stays the owner's choice there *(added 2026-12-29, owner; TrStudio, Decision 9)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-RAG-201 CompletePartialAndMissingFilesReported` | [view](#d-req-rag-201) |
| REQ-FN-073 | `TechieRag.Terminals` shall be a NuGet package of its own that exposes its tools through the core `IToolHandler` contract; `TechieRag` and `TechieRag.Agents` shall gain no terminal or desktop dependency *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-073 TerminalsReferencesOnlyTheCore` | [view](#d-req-fn-073) |
| REQ-FN-074 | From inside a Mac Catalyst app, the package shall launch an interactive program with a controlling pseudoterminal, the program and each argument passed separately, and receive its output and send it input. A macOS console test alone does not prove this *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-074 ProgramGetsControllingTerminal` | [view](#d-req-fn-074) |
| REQ-FN-075 | On Windows the same interface shall run on ConPTY, reading the output to the end while the session shuts down so that closing never hangs; it is checked on the Windows laptop *(owner, 2026-12-29)* | In Progress | 50% | 2026-12-29 verify: not measured — needs the Windows laptop; [REQ-FN-075] ConPTY backend `Pty/WindowsPseudoTerminal.cs` compiles; job object create, configure and assign are now checked before the child resumes, a failure ends it and fails the start (`Pty/ChildContainment.cs`, stand-in test under REQ-FN-078); the real calls are unproven until the laptop | [view](#d-req-fn-075) |
| REQ-FN-076 | The host shall keep sessions across chat turns, each with a unique id apart from its name, and record its program, arguments, working folder, size, process id, start time, last output time and state. The state tells a live session, the end of the launched process with its exit code, a failure to start and a closed session apart; a shell outlives the commands typed into it; only an exit code actually observed is reported; several sessions run at once *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-076 KnownExitCodeIsReported` | [view](#d-req-fn-076) |
| REQ-FN-077 | Terminal bytes shall stream to the host's local window, never to the model. The package shall keep a bounded, numbered history read from a cursor, reporting when the cursor fell out of it, and shall interpret terminal controls to rebuild the current screen: cursor moves, overwritten text, UTF-8 characters split across reads and the alternate screen. Chat gets plain text only *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-077 OverwrittenTextShowsFinalState`; [REQ-FN-077] a line with no newline is bounded and says how much was cut — `EndlessLineIsBounded` | [view](#d-req-fn-077) |
| REQ-FN-078 | A session shall take text, Return, the arrow keys, Escape and Ctrl+C, and shall resize. Interrupting is separate from closing; closing ends only the owned session and its children; resources are released on exit, cancellation and failure; the last output and the exit result stay for a final read *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-078 CloseEndsOnlyOwnedProcesses`; [REQ-FN-078] no blocking write under a lock (`FullTerminalNeverBlocksCloseOrOwner`); query answers wait in a bounded queue, drops logged (`QueryAnswerWaitsForRoom`); close by terminal, session and descent (`CloseEndsGrandchildThatLeftItsParent`) | [view](#d-req-fn-078) |
| REQ-FN-079 | The host shall be told of new output, of the end of the program and of a possible request for input: a prompt on the screen is evidence of a possible wait, silence alone proves nothing, and the lines concerned are handed over for the owner. A wait shall end on exit, on new output or on a given text, with a time limit; cancelling a wait leaves the session alive *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-079 PromptAtCursorIsPossibleWait` | [view](#d-req-fn-079) |
| REQ-FN-080 | The package shall expose `terminal_open`, `terminal_list`, `terminal_read`, `terminal_type`, `terminal_wait`, `terminal_interrupt` and `terminal_close`. The host supplies the account and the project or workspace, never the model; a host lists, reads and controls only the sessions it opened in that scope; nothing attaches by process id or window title *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-080 OtherAccountIsDenied` | [view](#d-req-fn-080) |
| REQ-NFR-008 | The tools shall be off by default, and every operation shall be approved through the host before it acts: a launch shows the exact program, arguments and folder; input shows the exact text or keys. A working folder is not a sandbox. Host restrictions hold inside an interactive shell; output is untrusted data; the agent never grants a permission or answers a password prompt; when the owner types or the prompt changes, pending agent input is dropped and needs fresh approval *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-NFR-008 ToolsAreOffByDefault`; [REQ-NFR-008] one approval check before every agent byte; the prompt is checked after each output step, so the first non-echo change ends approval however output is chunked — `EveryAgentInputEndsOnOwnerActionOrPromptChange`, `ApprovalResultDoesNotDependOnChunks` | [view](#d-req-nfr-008) |
| REQ-NFR-009 | Secrets shall be filtered from every result bound for the model and from logs, and raw terminal bytes shall never reach the model *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-NFR-009 KnownSecretShapesAreHidden`; [REQ-NFR-009] screen fed in steps; key text marked where drawn; marks on an unfinished line kept through resize until the line is judged — `KeyLineCutByResizeStaysHidden`, `HiddenTextDoesNotDependOnChunks`, `KeyHiddenWhenScrolledInOneChunk` | [view](#d-req-nfr-009) |
| REQ-FN-081 | The locally packed package shall be proven from a clean Mac Catalyst test app in this repository, with a deterministic interactive test program: a known exit code, a prompt without a newline and its answer, live output, a full-screen redraw, resize, interruption, close with a child running, two sessions at once, access denied across accounts, secret filtering and the owner taking over; the tools are tested with a fake caller. The package and the packages it needs stay in a project-local ignored feed for the Chatur and Sevak runs. If codex is installed, its first screen is checked in an isolated test profile without the owner's account, settings or a model call, and reported apart *(owner, 2026-12-29)* | Verified | 100% | 2026-12-29 verify: PASS — test `REQ-FN-081 InterruptLinesReadFromCursor`; [REQ-FN-081] repair: the interrupt check missed lines printed before its wait began; it now reads from the cursor taken before the interrupt (no wait lengthened); 20 of 20 repeats passed under full load, the old check would have failed 5 — `InterruptCheckHoldsUnderLoad`; feed nupkg/terminals 1.3.0-terminals.20261229b, Catalyst proof 12 of 12 | [view](#d-req-fn-081) |

**Status values:** `Not Started` · `In Progress` · `Implemented` · `Verified` · `Done (pre-existing)` · `Needs re-verify` · `PARTIAL` · `FAIL` · `Blocked` · `Owner-UAT` · `N/A`.

## RAG / AI requirements

<a id="d-req-rag-114"></a>
- **REQ-RAG-114** — Pinned-document retrieval shall run one filtered search over all of a workspace's pinned documents instead of one search per document *(Sevak feedback TR-RAG-010)*. *BRD:* BRD-174
  - *Acceptance:* When a developer asks a question in a workspace with five pinned documents, then one vector search covers all five.

<a id="d-req-rag-115"></a>
- **REQ-RAG-115** — Pinned results shall follow the workspace's own rerank switch, and the API documentation shall state the rule *(Sevak feedback TR-RAG-011)*. *BRD:* BRD-175
  - *Acceptance:* When a workspace turns reranking off while the library default has it on, then pinned results are not reranked.

<a id="d-req-rag-116"></a>
- **REQ-RAG-116** — A public `IWorkspaceManager` interface shall describe the workspace manager, `WorkspaceManager` shall implement it, and the library shall accept a stand-in through it, so a host can unit-test services built on workspaces *(Sevak feedback TR-RAG-013)*. *BRD:* BRD-176
  - *Acceptance:* When a developer passes a test double of `IWorkspaceManager` to a service, then the service runs without building a library client.

<a id="d-req-rag-117"></a>
- **REQ-RAG-117** — A connector run that is cancelled or fails part-way shall still hand back the sync state and the per-item reasons gathered so far, so the next run resumes instead of starting over *(Sevak feedback TR-RAG-022, the part BRD-127 left open)*. *BRD:* BRD-177
  - *Acceptance:* When a developer cancels a run after 3 of 10 items, then the sync state for those 3 items is returned.

<a id="d-req-rag-118"></a>
- **REQ-RAG-118** — Each item result shall say Failed or Skipped as a typed value, byte sizes in reasons shall be formatted the same on every machine, and the metadata builder connector ingestion uses shall be public *(Sevak feedback TR-RAG-023)*. *BRD:* BRD-178
  - *Acceptance:* When an item is skipped for size on a German-language machine, then its outcome reads Skipped and its size has no thousands separator.

<a id="d-req-rag-119"></a>
- **REQ-RAG-119** — Mail content nested past the parser's depth limit shall be reported in a new optional notes list on the parsed message, never dropped without notice; the list is an addition, so existing callers are unaffected *(Sevak feedback TR-RAG-035)*. *BRD:* BRD-180
  - *Acceptance:* When a developer parses a message nested past the depth limit, then the parsed message carries a note naming the skipped part.

<a id="d-req-rag-120"></a>
- **REQ-RAG-120** — Text ingestion shall take an optional caller key and replace the earlier document stored under that key; `IngestConnectorAsync` shall pass the connector's item id as the key *(Sevak feedback TR-RAG-026)*. *BRD:* BRD-179
  - *Acceptance:* When a developer ingests text twice under the same key, then the document list holds one document with the second text.

<a id="d-req-rag-121"></a>
- **REQ-RAG-121** — Registering a tool name a second time shall replace its definition as well as its handler, so the tool list sent to the model holds each name once *(Sevak feedback TR-RAG-039)*. *BRD:* BRD-181
  - *Acceptance:* When a developer registers the same tool name twice, then the tool list sent to the model contains that name once.

<a id="d-req-rag-122"></a>
- **REQ-RAG-122** — When an app gives no folder for a SQLite database, an existing `techierag.db` in the folder the app runs from shall be used, with a logged warning naming that folder. Otherwise the database shall be created in the per-user TechieRag folder the models use, under `data/<app name>/`. The location follows the models' override order (a folder set in code, then an environment variable, then the per-user default), and a public property returns it. Each app gets its own sub-folder, so two apps never share one database *(Sevak feedback TR-RAG-040; owner decision 2026-10-06: warn and keep existing files, never move them)*. *BRD:* BRD-182
  - *Acceptance:* When a new app builds the library naming no database folder, then the database is created under the per-user TechieRag data folder for that app.

<a id="d-req-rag-123"></a>
- **REQ-RAG-123** — `FlowNodeCatalog.CreateNode` shall take an optional step name, and its documentation shall say a host should set its own, localized name *(Sevak feedback TR-RAG-042)*. *BRD:* BRD-183
  - *Acceptance:* When a developer creates a node with a step name, then the node carries that name instead of the English one.

<a id="d-req-rag-124"></a>
- **REQ-RAG-124** — A flow definition shall say whether any of its steps calls a language model and list those steps *(Sevak feedback TR-RAG-043)*. *BRD:* BRD-184
  - *Acceptance:* When a developer asks a flow with one model step whether it uses a model, then it answers yes and lists that step.

<a id="d-req-rag-152"></a>
- **REQ-RAG-152** — The PostgreSQL path shall be proven end to end on a real PostgreSQL 18 with pgvector that the test harness starts in Docker: `UsePgVector` for the vectors and the PostgreSQL conversation and workspace stores in the same database, reached through one `UsePostgres(connectionString)` builder call, with `LivePgVectorStoreTests` (BRD-157) and live store tests run in CI, so a host can offer its users a server database of their own *(Sevak feedback TR-RAG-055; Sevak phase 4, BRD-182 to BRD-185; owner, 2026-11-07)* The live tests read their connection string from a settings file beside the tests (a git-ignored `livetests.settings.json` with a committed example), never from an environment variable (owner's rule, 2026-11-07; today `LivePostgresFactAttribute` reads `TechieRagTestPostgres`).. *BRD:* BRD-210
  - *Acceptance:* When a developer runs the live PostgreSQL tests on PostgreSQL end to end against the harness-started server, then vectors, conversations and workspaces round-trip in one database.

## Local model fit check

- <a id="d-req-rag-125"></a> **REQ-RAG-125** A host shall be able to check, before any download, whether a local model can run and fit on this device, and a load shall refuse a model that cannot fit before downloading it *(Sevak feedback TR-RAG-047)*. *BRD:* BRD-185
  - *Acceptance:* When a developer checks a local model that cannot fit before its download, then the check says so without a request, and loading it refuses before the download.


## Model routing

- <a id="d-req-rag-126"></a> **REQ-RAG-126** The library shall list the models a connector or route serves, for LM Studio, Ollama and every OpenAI-compatible connector *(Lekhak feedback TR-RAG-004)*. *BRD:* BRD-186
  - *Acceptance:* When a developer asks for the models of an LM Studio, Ollama or OpenAI-compatible connector on Model routing, then the model ids that service reports are returned

- <a id="d-req-rag-127"></a> **REQ-RAG-127** Creating a provider from a model name shall take an optional endpoint, so a local runtime on another machine needs no rebuilt route *(Lekhak feedback TR-RAG-005)*. *BRD:* BRD-187
  - *Acceptance:* When a developer creates a provider for lmstudio/<model> with an endpoint on Model routing, then its requests go to that endpoint

- <a id="d-req-rag-128"></a> **REQ-RAG-128** The library shall choose a model for a piece of work: a small model reads the request and a list of candidate models (each with a tier, notes and cost) and returns one candidate's id and the reason, so a host can show and log the choice *(Chatur feedback TR-RAG-006)*. *BRD:* BRD-188
  - *Acceptance:* When a developer asks the chooser to pick between candidate models for a request on Model routing, then one candidate's id and the small model's reason are returned

- <a id="d-req-rag-130"></a> **REQ-RAG-130** The library shall take two generic routes, openai-compatible/<model> and anthropic-compatible/<model>, that reach any service at an endpoint the app gives (its Base URL or an @https:// suffix on the route), refuse with a clear message when no endpoint is given, and list models where the service offers /models *(owner report from Lekhak's provider page)*. *BRD:* BRD-190
  - *Acceptance:* When a developer creates a provider for openai-compatible/<model> or anthropic-compatible/<model> with an endpoint and key on Model routing, then requests reach that endpoint; missing either, it is refused

- <a id="d-req-rag-131"></a> **REQ-RAG-131** The library shall have a venice connector, so venice/<model> reaches https://api.venice.ai/api/v1 with Venice's own system prompt switched off *(owner report from Lekhak's provider page)*. *BRD:* BRD-191
  - *Acceptance:* When a developer creates a provider for venice/zai-org-glm-5-1 on Model routing, then requests reach Venice with Venice's own system prompt switched off

- <a id="d-req-rag-132"></a> **REQ-RAG-132** The connector catalog shall describe itself for app screens through one public method: per connector its display name, whether it needs a key, whether it needs an endpoint, local or hosted, default endpoint and one example route *(owner report from Lekhak's provider page)*. *BRD:* BRD-192
  - *Acceptance:* When an app calls LlmConnectorCatalog.Describe() on Model routing, then every connector, venice and both generic routes included, has an example route that resolves to it

- <a id="d-req-rag-133"></a> **REQ-RAG-133** The Anthropic provider shall keep the path of its endpoint, so an Anthropic-compatible service under a path is reached *(owner report from Lekhak's provider page)*. *BRD:* BRD-193
  - *Acceptance:* When a developer points the Anthropic provider at https://api.z.ai/api/anthropic on Model routing, then messages go to https://api.z.ai/api/anthropic/v1/messages

- <a id="d-req-rag-134"></a> **REQ-RAG-134** A failed LLM call shall carry the provider's error text: status code, trimmed response body and the provider's own error message, in a typed exception that is still an HttpRequestException *(Lekhak feedback TR-RAG-007)*. *BRD:* BRD-194
  - *Acceptance:* When a service on Model routing answers a chat with 404 and an error message, then the thrown LlmHttpException carries that message, the body and the status

## Local model lifetime

- <a id="d-req-rag-129"></a> **REQ-RAG-129** Disposing a local model provider shall cancel or wait for the calls already inside it, free the native model only once none is left, and make every call that resumes afterwards throw ObjectDisposedException before it touches the model *(Sevak feedback TR-RAG-053)*. *BRD:* BRD-189
  - *Acceptance:* When a developer disposes a local provider on Local model lifetime while three calls are inside, then each ends with ObjectDisposedException and the model is freed once



## LLM streaming

- <a id="d-req-rag-137"></a> **REQ-RAG-137** Streamed thinking text shall reach the host as its own event (Chatur feedback TR-RAG-008). *BRD:* BRD-195
  - *Acceptance:* When a reasoning model streams reasoning_content on Model routing, then each fragment arrives as a Thinking event and the TextDelta events hold only the answer

- <a id="d-req-rag-138"></a> **REQ-RAG-138** A leading `<think>` block in the answer shall be split into the thinking stream (Chatur feedback TR-RAG-009). *BRD:* BRD-196
  - *Acceptance:* When a model on Model routing opens its answer with a `<think>` block, then the block arrives as Thinking events and the answer text holds only the answer

- <a id="d-req-rag-139"></a> **REQ-RAG-139** The Anthropic provider shall send extended-thinking blocks as thinking text, streamed and whole, and send them back on tool-using turns (owner request, 2026-10-29). *BRD:* BRD-197
  - *Acceptance:* When a recorded Anthropic reply on Model routing carries a thinking block, then Thinking events and LlmResponse.Thinking hold it and the answer text holds only the answer

- <a id="d-req-rag-140"></a> **REQ-RAG-140** The Gemini provider shall send thought parts as thinking text, streamed and whole, and report the thought token count (owner request, 2026-10-29). *BRD:* BRD-198
  - *Acceptance:* When a recorded Gemini reply on Model routing carries a thought part, then Thinking holds it, the answer text is clean, and the thought token count is reported

- <a id="d-req-rag-141"></a> **REQ-RAG-141** The Ollama provider shall send its thinking field, and a leading `<think>` block, as thinking text, streamed and whole (owner request, 2026-10-29). *BRD:* BRD-199
  - *Acceptance:* When a recorded Ollama reply on Model routing carries a thinking field or opens with a `<think>` block, then Thinking holds it and the answer text is clean

- <a id="d-req-rag-142"></a> **REQ-RAG-142** The local model provider shall split a leading `<think>` block out of the answer, streamed and whole (owner request, 2026-10-29). *BRD:* BRD-200
  - *Acceptance:* When a local model on Model routing opens its answer with a `<think>` block, then Thinking holds the block and the answer text holds only the answer

- <a id="d-req-rag-143"></a> **REQ-RAG-143** The ChatGPT subscription provider shall send its reasoning summary as thinking text, streamed and whole, with the reasoning token count (owner request, 2026-10-29). *BRD:* BRD-201
  - *Acceptance:* When a recorded subscription stream on Model routing carries reasoning summary text, then Thinking events hold it, the answer is clean, and the reasoning count is reported

- <a id="d-req-rag-144"></a> **REQ-RAG-144** The AI reference shall name the providers that send thinking text and the ones that cannot, with the rules every provider keeps (owner request, 2026-10-29). *BRD:* BRD-202
  - *Acceptance:* When a developer reads the thinking section of the AI reference on Model routing, then every built-in provider is listed as sending thinking or not, with the reason

## Page: Local picture reading (`LocalModel`, `LocalLlmProvider` as `IMultimodalLlmProvider`, `ChatImage`, `ChatContentPart`)

<a id="d-req-rag-145"></a>
- **REQ-RAG-145** — TechieRag.Local shall download, check and load a model that reads pictures from Hugging Face the same way it loads text models today (terms, fit check, fingerprint check, then load), with ONNX Runtime GenAI's multimodal processor. The catalogue shall name one that runs on a laptop CPU: Phi-3.5-vision-instruct, `microsoft/Phi-3.5-vision-instruct-onnx`, folder `cpu_and_mobile/cpu-int4-rtn-block-32-acc-level-4` (MIT, about 3.2 GB), pinned to one commit *(owner, added 2026-11-05)*. *BRD:* BRD-203
  - *Acceptance:* When a developer loads the Phi-3.5 vision model on Local picture reading on a CPU-only laptop, then its files download, pass their fingerprints and load.

<a id="d-req-rag-146"></a>
- **REQ-RAG-146** — On a machine with a GPU the catalogue shall name a GPU model that reads pictures: Phi-4-multimodal-instruct, `microsoft/Phi-4-multimodal-instruct-onnx`, folder `gpu/gpu-int4-rtn-block-32` (MIT, about 5.1 GB), pinned to one commit, loaded through an ONNX Runtime GenAI GPU runtime. Asking for it where no GPU runtime is present shall refuse before the download with a message saying so *(owner, added 2026-11-05; which GPU runtime is open, see the Decision Request)*. *BRD:* BRD-204
  - *Acceptance:* When a developer loads the Phi-4 multimodal model on Local picture reading, then it loads with the GPU runtime and refuses before any download without it.

<a id="d-req-rag-147"></a>
- **REQ-RAG-147** — The local provider shall implement `IMultimodalLlmProvider`: a chat turn with one or more `ChatImage` parts shall reach a model that reads pictures, in order with the text, and the answer comes back as text like any other chat *(owner, added 2026-11-05)*. *BRD:* BRD-205
  - *Acceptance:* When a developer on Local picture reading sends a turn with two images to a vision model, then both reach the model and text comes back.

<a id="d-req-rag-148"></a>
- **REQ-RAG-148** — The model catalogue shall say per model whether it reads pictures, for built-in models and for a model named by its Hugging Face repository (read from the model's own configuration), and `SupportsInput(Image)` shall give the same answer for the loaded model *(owner, added 2026-11-05)*. *BRD:* BRD-206
  - *Acceptance:* When a developer on Local picture reading lists the catalogue, then the two vision models say they read pictures and Qwen2.5 0.5B and Phi-3 mini say they do not.

<a id="d-req-rag-149"></a>
- **REQ-RAG-149** — The DevGuide shall have one sample on the local provider: a picture in, text out, with the same `ChatImage` and `ChatContentPart` code a hosted provider takes *(owner, added 2026-11-05)*. *BRD:* BRD-207
  - *Acceptance:* When a developer on Local picture reading runs the DevGuide sample on a picture, then the local model's text description comes back.

<a id="d-req-rag-150"></a>
- **REQ-RAG-150** — A test with one fixed picture of a calendar page, kept in the test fixtures, shall send it to the local vision model and check that the text contains each meeting title and time on that page *(owner, added 2026-11-05)*. *BRD:* BRD-208
  - *Acceptance:* When the calendar-page test runs on Local picture reading, then every meeting title and its time on the fixed picture appears in the model's text.

<a id="d-req-rag-151"></a>
- **REQ-RAG-151** — A local model that does not read pictures, given a chat turn with an image, shall throw a clear error naming the model before any inference; an image is never dropped without notice *(owner, added 2026-11-05; today the template formatter keeps only the text parts)*. *BRD:* BRD-209
  - *Acceptance:* When a developer on Local picture reading sends an image to Phi-3 mini, then the call throws an error naming Phi-3 mini before inference.

## Page: Host data skill (`HostDataSkill`, `IHostEntity`, `HostDataChange`)

<a id="d-req-rag-153"></a>
- **REQ-RAG-153** — The library shall offer a host-data skill: a host registers its own entities (name, fields, and handlers to list, read, create, update and delete) and the agent gets one tool set for them, so a host's assistant can read and change the host's data in plain words *(Sevak feedback TR-RAG-056; Sevak BRD-203; owner, 2026-11-07)*. *BRD:* BRD-211
  - *Acceptance:* When a developer registers a "task" entity on Host data skill and a user asks for a task, then the create handler runs with the extracted fields.

<a id="d-req-rag-154"></a>
- **REQ-RAG-154** — Every change the host-data skill makes shall come back to the host as a typed change record (entity, id, before, after, the turn that caused it), and the skill shall reverse a record on request through the host's own handlers, so a host can show a card with Undo *(Sevak feedback TR-RAG-057; Sevak BRD-204; owner, 2026-11-07)*. *BRD:* BRD-212
  - *Acceptance:* When a developer calls Undo with a change record on Host data skill, then the entity is restored to its "before" state through the host's handler.

## Page: Image generation (`IImageGenerationProvider`, `GenerateImageAsync`)

<a id="d-req-rag-155"></a>
- **REQ-RAG-155** — The library shall generate images: an `IImageGenerationProvider` with `GenerateImageAsync(prompt, size, options)` returning the image bytes, its media type and the usage, for OpenAI, Gemini and Venice, routed like the chat providers, with no key ever persisted; this re-scopes BRD-161 for images only *(Sevak feedback TR-RAG-058; Sevak BRD-127 and BRD-281; owner, 2026-11-07)*. *BRD:* BRD-213
  - *Acceptance:* When a developer calls GenerateImageAsync on Image generation with a prompt, a size and a keyed provider, then PNG bytes of that size and the usage come back.

<a id="d-req-rag-156"></a>
- **REQ-RAG-156** — Image generation shall take an `openai-compatible/<model>` route that reaches any service speaking OpenAI's image format at an endpoint the app gives (its Base URL or an `@https://` suffix on the route, as the chat route does), and refuse it with a clear message when no endpoint is given *(owner, 2026-11-08)*. *BRD:* BRD-214
  - *Acceptance:* When a developer creates openai-compatible/<model> on Image generation with an endpoint and key, then requests reach that endpoint; without an endpoint, it is refused.

<a id="d-req-rag-157"></a>
- **REQ-RAG-157** — Image generation shall take an `azure-openai/<deployment>` route to an Azure OpenAI resource: the resource endpoint is required, the key goes in the `api-key` header, and the library sets the `api-version` *(owner, 2026-11-08)*. *BRD:* BRD-215
  - *Acceptance:* When a developer creates azure-openai/<deployment> on Image generation with an endpoint and key, then the request reaches that deployment with the api-key header.



## Built-in model JSON

- <a id="d-req-rag-174"></a> **REQ-RAG-174** The built-in model shall answer a JSON call on a native build without guidance, whether the guidance error comes from SetGuidance or from making the generator (Sevak TR-RAG-067). *BRD:* BRD-232
  - *Acceptance:* When a developer makes a JSON call on Built-in model JSON on a build without guidance, then the call answers and later calls skip guidance.


## LLM streaming

- <a id="d-req-rag-176"></a> **REQ-RAG-176** A tool call cut off at the output limit shall be reported to the caller: the stream's completed event and the agent loop's response say the limit was hit and carry the cut-off call, never run (Chatur TR-RAG-010). *BRD:* BRD-233
  - *Acceptance:* When a developer streams a call on LLM streaming that stops mid tool call, then Completed has OutputLimitReached true and the IncompleteToolCall.


## Mail actions

- <a id="d-req-rag-178"></a> **REQ-RAG-178** A parsed mail message shall give its HTML part decoded, and a move or Trash shall report the UID the target folder gave the message when the server sends COPYUID (Sevak TR-RAG-066). *BRD:* BRD-234
  - *Acceptance:* When a developer parses a message and moves it on Mail actions, then Html holds the HTML part and NewUid names the moved message.

## Page: Picture and video models (`MediaGenerator`, `PictureRequest`, `VideoRequest`, `MediaProgress`, `MediaResult`, package `TechieRag.Media`)

<a id="d-req-rag-179"></a>
- **REQ-RAG-179** — An app shall ask TechieRag for a picture with one call, `MediaGenerator.GeneratePictureAsync(PictureRequest)`, and get back a PNG file and progress, made in its own process by stable-diffusion.cpp *(owner, 2026-12-24)*. *BRD:* BRD-235
  - *Acceptance:* When a developer calls GeneratePictureAsync on Picture and video models with a prompt, then a PNG is written and progress reported.

<a id="d-req-rag-180"></a>
- **REQ-RAG-180** — An app shall ask TechieRag for a talking clip with one call, `MediaGenerator.GenerateVideoAsync(VideoRequest)`, giving a line of direction, the pictures of the people and their voice samples, and get back an MP4 with sound and progress, made in its own process by the MiniMax H3 engine *(owner, 2026-12-24)*. *BRD:* BRD-236
  - *Acceptance:* When a developer calls GenerateVideoAsync on Picture and video models with pictures and a voice sample, then an MP4 with sound is written.

<a id="d-req-rag-181"></a>
- **REQ-RAG-181** — TechieRag shall download a media model's files from Hugging Face itself, into its own model folder (`<model root>/media/<model>`), signed in when a key is given, resumable, each file checked by size and SHA-256, and a file shared by two folders of the model fetched once *(owner, 2026-12-24)*. *BRD:* BRD-237
  - *Acceptance:* When a developer calls EnsureModelAsync on Picture and video models with a key, then the checked files land in the media folder.

<a id="d-req-rag-182"></a>
- **REQ-RAG-182** — The picture and video engines shall be carried as source inside TechieRag and built into native libraries by the package's own build, never started as a separate program; their origin, version and licence shall be recorded in the Architecture *(owner, 2026-12-24)*. *BRD:* BRD-238
  - *Acceptance:* When a developer builds TechieRag.Media on a Mac, then both native libraries are built and copied beside the app.

<a id="d-req-rag-183"></a>
- **REQ-RAG-183** — A small test program shall prove both calls on this Mac with real models: one picture from a small picture model, and one talking clip of the first speaking scene of reel-06, through TechieRag's public calls only *(owner, 2026-12-24)*. *BRD:* BRD-239
  - *Acceptance:* When the proof program runs on Picture and video models, then a real picture and a real talking clip are written.

<a id="d-req-rag-184"></a>
- **REQ-RAG-184** — A talking-clip run shall keep memory low by default: the H3 transformer read block by block from disk, one generation at a time per process, and a request refused before any download when it is not valid *(owner, 2026-12-24)*. *BRD:* BRD-240
  - *Acceptance:* When a developer calls GenerateVideoAsync on Picture and video models without a picture, then it fails at once and nothing downloads.

<a id="d-req-fn-072"></a>
- **REQ-FN-072** — `TechieRag.Media` shall ship as a NuGet package with the other TechieRag packages, at the version the tag sets: a macOS (Apple Silicon) job in both publishing workflows builds its native libraries, packs them under `runtimes/osx-arm64/native` and publishes the package with the others, which stay on Ubuntu; a project that references the package gets the native files beside its program with no step of its own; the pack-time version check covers the package and refuses it without its native files *(owner, through Jarvis, 2026-12-24 10:05, for TrStudio; REQ-FN-072)*. *BRD:* BRD-241
  - *Acceptance:* When a developer references TechieRag.Media from a package folder on Picture and video models, then the native files sit beside the program and MediaGenerator loads them.

<a id="d-req-rag-185"></a>
- **REQ-RAG-185** — `TechieRag.Media` shall describe every media model through one interface, `IMediaGenerator`: one generator stands for one model and describes itself (its route, the kinds of input it takes, what it gives out: picture, video, sound; its limits, its platform, its files with their source and revision, its engine), and it has one call, `GenerateAsync(input, progress, cancellation)`. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)*. *BRD:* BRD-242
  - *Acceptance:* When a developer asks a generator on Picture and video models to describe itself, then route, inputs, outputs, limits, platform, files with source and revision, and engine come back.

<a id="d-req-rag-186"></a>
- **REQ-RAG-186** — Each kind of work shall have its own input type: a picture from text; a clip from text; a clip from a picture; a talking clip from pictures and voices. A later kind (first and last frame, video to video, sound as a guide) is a further input type and changes nothing in `IMediaGenerator`. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)*. *BRD:* BRD-243
  - *Acceptance:* When a developer on Picture and video models passes each of the four input types through `GenerateAsync`, then a generator that takes it accepts it.

<a id="d-req-rag-187"></a>
- **REQ-RAG-187** — `MediaGeneratorFactory.CreateForModel(route, options)`, in the style of `ImageGenerationProviderFactory.CreateForModel`, shall return the implementation for a route; an app shall be able to register an implementation of its own; an unknown route shall be refused with the list of the known ones. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)*. *BRD:* BRD-244
  - *Acceptance:* When an app on Picture and video models registers its own generator, then the factory returns it for its route; an unknown route is refused listing the known ones.

<a id="d-req-rag-188"></a>
- **REQ-RAG-188** — Two implementations shall be made by moving today's code: one for the picture engine (stable-diffusion.cpp), one for the H3 engine. Each holds its own checks of its input; the frame grid and the low-memory choice belong to the H3 one. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)*. *BRD:* BRD-245
  - *Acceptance:* When a developer on Picture and video models asks the factory for `sd-turbo` and `MiniMax-H3`, then each implementation checks its own input and writes its file.

<a id="d-req-rag-189"></a>
- **REQ-RAG-189** — `MediaGenerator` shall stay as published: every public type, member, default and signature is kept, and its calls pass the work to the factory. Proven twice: by a comparison of the public surface with the published package, and by a small program built against the published package that runs unchanged with the new build. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)*. *BRD:* BRD-246
  - *Acceptance:* When a program built against the published package runs on the new build of Picture and video models, then it runs unchanged and the public surface matches.

<a id="d-req-rag-190"></a>
- **REQ-RAG-190** — A request shall be refused before any download, each with a message that names what is supported: a model the engine does not know; an input the model does not take; more reference files than the engine allows; a voice outside the allowed length; a platform that is not supported. The limits as the code holds them today, for H3: at most nine pictures, at most three voices and at most twelve reference files in total; each voice 2 to 15 seconds, and 15 seconds together *(limit amended 2026-12-26, owner's answer A to Decision 10)*. Today `GenerateVideoAsync` sends every model marked `TalkingVideo` to the H3 engine (`MediaGenerator.cs`, `ValidateVideo` and the call after it). Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)*. *BRD:* BRD-247
  - *Acceptance:* When a developer on Picture and video models makes each refused request against the stand-in download server, then each refusal names what is supported and nothing downloads.

<a id="d-req-rag-191"></a>
- **REQ-RAG-191** — A clip shall count as proven only when its spoken words are checked, through TechieRag's own `ISpeechToText`: a local implementation, an adapter for the speech check service on this machine and part of this work, whose address stands in the local test settings file. The result shows the line asked for beside the transcript, with times where the service gives them; sound that was not asked for (a tone, music) is checked apart from the words; missing times or disputed words are marked unresolved, never passed. The scene of 24 December is made again through the factory and checked so. A cancel during a picture run reaches the engine (today the bridge in `native/sd` drops the callback's answer), or the result says that the running step had to end first. Built and proven only with the model files already on the disk; a missing required file stops the run. Proof (owner, 2026-12-25): "When the scene of 24 December is made again through the factory, from both saved pictures, the direction and the voice sample, then a local implementation of ISpeechToText sends the clip's sound to the speech check service on this machine, whose address stands in the local test settings, in Hindi and with timed pieces; the words asked for stand beside the transcript with their times; unwanted music and tones are checked on their own; missing evidence or disputed words stay unresolved and prevent a pass; confirmed wrong words or unwanted sound count as failures; cancelling during a picture is proven on its own." *(owner, 2026-12-25)*. *BRD:* BRD-248
  - *Acceptance:* When the 24 December scene is remade through the factory on Picture and video models, then its words, times and unwanted sound are checked as the proof sentence says.

<a id="d-req-rag-201"></a>
- **REQ-RAG-201** — Before any download, TechieRag shall tell an app where a media model's files stand: for each required file its name, its size, whether it is present in the model folder and the bytes still needed, plus the total bytes still needed. Only the file list is fetched from Hugging Face, never a file's content. A file whose size matches is reported as present, which is not a verified check: the SHA-256 check stays in the download of BRD-237, unchanged. This is the file query that options A and B of Decision 9 share; how small files are checked stays the owner's choice there *(added 2026-12-29, owner; TrStudio, Decision 9)*. *BRD:* BRD-291
  - *Acceptance:* When a developer asks for file status on Picture and video models with files complete, missing and partial, then each shows size, presence and bytes needed; nothing downloads.

## Page: Terminal sessions (`TerminalHost`, `TerminalSession`, `TerminalToolHandler`, `ITerminalAuthorizer`, `TerminalScope` (package `TechieRag.Terminals`)`)

<a id="d-req-fn-073"></a>
- **REQ-FN-073** — `TechieRag.Terminals` shall be a NuGet package of its own that exposes its tools through the core `IToolHandler` contract; `TechieRag` and `TechieRag.Agents` shall gain no terminal or desktop dependency *(owner, 2026-12-29)*. *BRD:* BRD-292
  - *Acceptance:* When a developer packs TechieRag.Terminals on Terminal sessions, then it references only the core package, and neither TechieRag nor TechieRag.Agents references terminal code.

<a id="d-req-fn-074"></a>
- **REQ-FN-074** — From inside a Mac Catalyst app, the package shall launch an interactive program with a controlling pseudoterminal, the program and each argument passed separately, and receive its output and send it input. A macOS console test alone does not prove this *(owner, 2026-12-29)*. *BRD:* BRD-293
  - *Acceptance:* When the Catalyst proof app opens the test program on Terminal sessions, then the program's own terminal is the pseudoterminal, its output arrives and the input sent reaches it.

<a id="d-req-fn-075"></a>
- **REQ-FN-075** — On Windows the same interface shall run on ConPTY, reading the output to the end while the session shuts down so that closing never hangs; it is checked on the Windows laptop *(owner, 2026-12-29)*. *BRD:* BRD-294
  - *Acceptance:* When the proof runs on the Windows laptop on Terminal sessions, then a program opens on ConPTY, answers input and closes without hanging.

<a id="d-req-fn-076"></a>
- **REQ-FN-076** — The host shall keep sessions across chat turns, each with a unique id apart from its name, and record its program, arguments, working folder, size, process id, start time, last output time and state. The state tells a live session, the end of the launched process with its exit code, a failure to start and a closed session apart; a shell outlives the commands typed into it; only an exit code actually observed is reported; several sessions run at once *(owner, 2026-12-29)*. *BRD:* BRD-295
  - *Acceptance:* When one of two sessions exits 3 on Terminal sessions, then the list shows it ended with 3 beside a live one; a missing program fails without exit code.

<a id="d-req-fn-077"></a>
- **REQ-FN-077** — Terminal bytes shall stream to the host's local window, never to the model. The package shall keep a bounded, numbered history read from a cursor, reporting when the cursor fell out of it, and shall interpret terminal controls to rebuild the current screen: cursor moves, overwritten text, UTF-8 characters split across reads and the alternate screen. Chat gets plain text only *(owner, 2026-12-29)*. *BRD:* BRD-296
  - *Acceptance:* When the test program redraws a full screen on Terminal sessions, then a read returns the final screen as plain text; a cursor older than the history reports the loss.

<a id="d-req-fn-078"></a>
- **REQ-FN-078** — A session shall take text, Return, the arrow keys, Escape and Ctrl+C, and shall resize. Interrupting is separate from closing; closing ends only the owned session and its children; resources are released on exit, cancellation and failure; the last output and the exit result stay for a final read *(owner, 2026-12-29)*. *BRD:* BRD-297
  - *Acceptance:* When a session is resized, interrupted, closed with a child running on Terminal sessions, then it sees the size, survives interrupts, ends with only its child, keeping screen and result.

<a id="d-req-fn-079"></a>
- **REQ-FN-079** — The host shall be told of new output, of the end of the program and of a possible request for input: a prompt on the screen is evidence of a possible wait, silence alone proves nothing, and the lines concerned are handed over for the owner. A wait shall end on exit, on new output or on a given text, with a time limit; cancelling a wait leaves the session alive *(owner, 2026-12-29)*. *BRD:* BRD-298
  - *Acceptance:* When the test program prompts without a newline on Terminal sessions, then the host gets the prompt line, a wait for it ends, a cancelled wait leaves the session live.

<a id="d-req-fn-080"></a>
- **REQ-FN-080** — The package shall expose `terminal_open`, `terminal_list`, `terminal_read`, `terminal_type`, `terminal_wait`, `terminal_interrupt` and `terminal_close`. The host supplies the account and the project or workspace, never the model; a host lists, reads and controls only the sessions it opened in that scope; nothing attaches by process id or window title *(owner, 2026-12-29)*. *BRD:* BRD-299
  - *Acceptance:* When a fake caller drives the seven tools on Terminal sessions, then each works in its own scope, and a session id from another account is refused as unknown.

<a id="d-req-nfr-008"></a>
- **REQ-NFR-008** — The tools shall be off by default, and every operation shall be approved through the host before it acts: a launch shows the exact program, arguments and folder; input shows the exact text or keys. A working folder is not a sandbox. Host restrictions hold inside an interactive shell; output is untrusted data; the agent never grants a permission or answers a password prompt; when the owner types or the prompt changes, pending agent input is dropped and needs fresh approval *(owner, 2026-12-29)*. *BRD:* BRD-300
  - *Acceptance:* When an agent types on Terminal sessions after owner typing, a prompt change, or a password or permission prompt, then nothing is sent; approval or the owner is needed again.

<a id="d-req-nfr-009"></a>
- **REQ-NFR-009** — Secrets shall be filtered from every result bound for the model and from logs, and raw terminal bytes shall never reach the model *(owner, 2026-12-29)*. *BRD:* BRD-301
  - *Acceptance:* When the test program prints an API key and a password on Terminal sessions, then every tool result and log line shows them masked.

<a id="d-req-fn-081"></a>
- **REQ-FN-081** — The locally packed package shall be proven from a clean Mac Catalyst test app in this repository, with a deterministic interactive test program: a known exit code, a prompt without a newline and its answer, live output, a full-screen redraw, resize, interruption, close with a child running, two sessions at once, access denied across accounts, secret filtering and the owner taking over; the tools are tested with a fake caller. The package and the packages it needs stay in a project-local ignored feed for the Chatur and Sevak runs. If codex is installed, its first screen is checked in an isolated test profile without the owner's account, settings or a model call, and reported apart *(owner, 2026-12-29)*. *BRD:* BRD-302
  - *Acceptance:* When the Catalyst proof app built from the local feed runs on Terminal sessions, then all eleven checks pass and their evidence is kept.

