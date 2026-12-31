# TechieRag — Business Requirements — Phase 3: Consumer feedback from Sevak

| | |
|---|---|
| App | TechieRag |
| Kind | library |
| Size | Medium |
| Phase | 3 of 3 |
| Status | Approved |
| Date | 2026-10-06 |

## 1. Summary

Phase 3 takes the Sevak-reported defects still unfixed on 2026-10-06, each checked against the source that day. Their own phase keeps phase 2, waiting for UAT, closed and under 100 items. The items make workspaces testable and faster, make connector runs survive a cancel, let re-syncs replace a document, report what the mail parser drops, stop duplicate tool definitions, answer two flow-builder questions, and give an app that names no database folder a stable per-app location without moving existing data. Ids run on from phase 2: BRD-174 to BRD-193. Added later: BRD-185 (fit check), BRD-186 and 187 (Lekhak), BRD-188 (Chatur), BRD-189 (Sevak), BRD-190 to 193 (routes, from Lekhak's page), BRD-194 (Lekhak, provider error text), BRD-195 and 196 (Chatur, thinking text), BRD-197 to 202 (owner, thinking text for every provider), BRD-203 to 209 (owner, local picture reading), BRD-210 to BRD-213 (owner, 2026-11-07: what Sevak's assistant phases need: PostgreSQL end to end, the host-data skill, image generation), BRD-214 and 215 (owner, 2026-11-08: openai-compatible and Azure OpenAI image routes), BRD-242 to BRD-248 (owner, 2026-12-25: the media package as an interface with implementations chosen by a factory), BRD-291 to 302 (owner, 2026-12-29; from 292: terminals), BRD-303 to 306 (owner, 2026-12-31: four repairs reported by TrStudio and Kal), BRD-307 to 309 (owner, 2026-12-31: local packages made on the Mac). Each item names the entry it answers.

## 2. Screens and flow

Each row is a public surface this phase extends; the Route column names its entry point. No mockups exist for a library.

| Screen | Route | Role | Mockup | Fields |
|---|---|---|---|---|
| Workspace pinning and testing | `WorkspaceManager`, `ITechieRag.GetWorkspaceManager()` | Developer | — (library, no mockup) | pinned documents, rerank switch, interface |
| Connector run results | `ConnectorRunner`, `ConnectorItemFailure`, `MimeParser` | Developer | — (library, no mockup) | sync state on cancel, item outcome, parse notes |
| Document replace on re-ingest | `ITechieRag.IngestTextAsync`, `IngestConnectorAsync` | Developer | — (library, no mockup) | document key, replace |
| Tool registry | `ToolRegistry` | Agent builder | — (library, no mockup) | tool name, definition, handler |
| Storage defaults | `UseSqliteVec()`, `PersistenceConfig.ConnectionString`, the data folder | App developer | — (library, no mockup) | database path, data root, app name |
| Flow step names and model use | `FlowNodeCatalog`, `FlowDefinition` | Agent builder | — (library, no mockup) | step name, uses a model |
| Local model fit check | `LocalLlmProvider`, `LocalModel`, `AvailableMemory` | App developer | — (library, no mockup) | runtime available, memory needed, memory free, download progress |
| Model routing | `LlmProviderFactory.ListModelsAsync`, `LlmProviderFactory.CreateForModel`, `ModelChooser` | App developer | — (library, no mockup) | connector, endpoint, model ids, candidates, chosen model, reason |
| Local model lifetime | `LocalLlmProvider.Dispose`, `LocalLlmProvider.DisposeAsync` | App developer | — (library, no mockup) | calls inside, memory freed |
| Local picture reading | `LocalModel`, `LocalLlmProvider` as `IMultimodalLlmProvider`, `ChatImage`, `ChatContentPart` | App developer | — (library, no mockup) | model, reads pictures, images in the turn, text out, error naming the model |
| PostgreSQL end to end | `UsePostgres`, `UsePgVector`, the live PostgreSQL tests | App developer | — (library, no mockup) | connection string, vectors, conversations, workspaces in one database |
| Host data skill | `HostDataSkill`, `IHostEntity`, `HostDataChange` | Agent builder | — (library, no mockup) | entity, fields, handlers, change record, undo |
| Image generation | `IImageGenerationProvider`, `GenerateImageAsync` | App developer | — (library, no mockup) | prompt, size, provider, bytes, media type, usage |
| Built-in model JSON | `LocalLlmProvider`, `LlmCompletionOptions.JsonSchema` | App developer | — (library, no mockup) | JSON schema, answer |
| LLM streaming | `ChatStreamEventsAsync`, `LlmStreamEvent`, `LlmResponse` | Agent builder | — (library, no mockup) | finish reason, output limit reached, incomplete tool call |
| Mail actions | `MimeParser`, `ParsedMailMessage`, `ImapMailActions`, `MailActionResult` | App developer | — (library, no mockup) | HTML, new UID, new UIDVALIDITY |
| Picture and video models | `MediaGenerator`, `PictureRequest`, `VideoRequest`, `MediaProgress`, `MediaResult`, `IMediaGenerator`, `MediaGeneratorFactory`, one input type per kind of work (package `TechieRag.Media`) | App developer | — (library, no mockup) | prompt, pictures, voice samples, seconds, output file, progress, Hugging Face key, route, generator description |
| Terminal sessions | `TerminalHost`, `TerminalSession`, `TerminalToolHandler`, `ITerminalAuthorizer`, `TerminalScope` (package `TechieRag.Terminals`) | Agent builder | — (library, no mockup) | program, arguments, folder, size, session id, state, exit code, screen, cursor, keys, account, workspace |

**Primary journey:**
1. A developer builds an app on the packages without naming a database folder; the data lands in the per-user TechieRag folder under the app's own name, and the log says where.
2. The app syncs a connector, cancels part-way, and resumes from the sync state it got back; changed items replace their earlier documents.
3. The developer unit-tests a service built on workspaces with a stand-in for the workspace manager.

## 3. Requirements

One item per thing the verifier will test, grouped by surface. Same rules as the phase-1 BRD.

### Workspace pinning and testing

Pinned documents cost one search, follow the workspace's own settings, and can be replaced in tests.

- **BRD-174** — Pinned-document retrieval shall run one filtered search over all of a workspace's pinned documents instead of one search per document *(Sevak feedback TR-RAG-010)* *Screen:* Workspace pinning and testing
  - *Acceptance:* When a developer asks a question in a workspace with five pinned documents, then one vector search covers all five.
- **BRD-175** — Pinned results shall follow the workspace's own rerank switch, and the API documentation shall state the rule *(Sevak feedback TR-RAG-011)* *Screen:* Workspace pinning and testing
  - *Acceptance:* When a workspace turns reranking off while the library default has it on, then pinned results are not reranked.
- **BRD-176** — A public `IWorkspaceManager` interface shall describe the workspace manager, `WorkspaceManager` shall implement it, and the library shall accept a stand-in through it, so a host can unit-test services built on workspaces *(Sevak feedback TR-RAG-013)* *Screen:* Workspace pinning and testing
  - *Acceptance:* When a developer passes a test double of `IWorkspaceManager` to a service, then the service runs without building a library client.

### Connector run results

A connector run keeps its place on a cancel, and its results and parse losses are reported in a form code can read.

- **BRD-177** — A connector run that is cancelled or fails part-way shall still hand back the sync state and the per-item reasons gathered so far, so the next run resumes instead of starting over *(Sevak feedback TR-RAG-022, the part BRD-127 left open)* *Screen:* Connector run results
  - *Acceptance:* When a developer cancels a run after 3 of 10 items, then the sync state for those 3 items is returned.
- **BRD-178** — Each item result shall say Failed or Skipped as a typed value, byte sizes in reasons shall be formatted the same on every machine, and the metadata builder connector ingestion uses shall be public *(Sevak feedback TR-RAG-023)* *Screen:* Connector run results
  - *Acceptance:* When an item is skipped for size on a German-language machine, then its outcome reads Skipped and its size has no thousands separator.
- **BRD-180** — Mail content nested past the parser's depth limit shall be reported in a new optional notes list on the parsed message, never dropped without notice; the list is an addition, so existing callers are unaffected *(Sevak feedback TR-RAG-035)* *Screen:* Connector run results
  - *Acceptance:* When a developer parses a message nested past the depth limit, then the parsed message carries a note naming the skipped part.

### Document replace on re-ingest

Re-syncing a source replaces documents instead of piling up copies.

- **BRD-179** — Text ingestion shall take an optional caller key and replace the earlier document stored under that key; `IngestConnectorAsync` shall pass the connector's item id as the key *(Sevak feedback TR-RAG-026)* *Screen:* Document replace on re-ingest
  - *Acceptance:* When a developer ingests text twice under the same key, then the document list holds one document with the second text.

### Tool registry

The model is told about each tool once.

- **BRD-181** — Registering a tool name a second time shall replace its definition as well as its handler, so the tool list sent to the model holds each name once *(Sevak feedback TR-RAG-039)* *Screen:* Tool registry
  - *Acceptance:* When a developer registers the same tool name twice, then the tool list sent to the model contains that name once.

### Storage defaults

An app that names no database folder gets a stable place of its own; an app that already has data keeps it.

- **BRD-182** — When an app gives no folder for a SQLite database, an existing `techierag.db` in the folder the app runs from shall be used, with a logged warning naming that folder. Otherwise the database shall be created in the per-user TechieRag folder the models use, under `data/<app name>/`. The location follows the models' override order (a folder set in code, then an environment variable, then the per-user default), and a public property returns it. Each app gets its own sub-folder, so two apps never share one database *(Sevak feedback TR-RAG-040; owner decision 2026-10-06: warn and keep existing files, never move them)* *Screen:* Storage defaults
  - *Acceptance:* When a new app builds the library naming no database folder, then the database is created under the per-user TechieRag data folder for that app.

### Flow step names and model use

A flow builder can name steps in its own language and ask whether a flow needs a model.

- **BRD-183** — `FlowNodeCatalog.CreateNode` shall take an optional step name, and its documentation shall say a host should set its own, localized name *(Sevak feedback TR-RAG-042)* *Screen:* Flow step names and model use
  - *Acceptance:* When a developer creates a node with a step name, then the node carries that name instead of the English one.
- **BRD-184** — A flow definition shall say whether any of its steps calls a language model and list those steps *(Sevak feedback TR-RAG-043)* *Screen:* Flow step names and model use
  - *Acceptance:* When a developer asks a flow with one model step whether it uses a model, then it answers yes and lists that step.

### Local model fit check

An app can tell whether the local model will run and fit before it offers the download.

- **BRD-185** — A host shall be able to check, before any download, whether a local model can run and fit on this device, and a load shall refuse a model that cannot fit before downloading it. Whether the platform has a local runtime, the free memory the model needs and the free memory the library measures shall be public, and a provider's download progress shall reach an option on that provider alone *(Sevak feedback TR-RAG-047, added 2026-10-07)* *Screen:* Local model fit check
  - *Acceptance:* When a developer checks a local model that cannot fit before its download, then the check says so without a request, and loading it refuses before the download.

### Model routing

A host can list a service's models, reach a service on another machine by its model name alone, reach any OpenAI- or Anthropic-compatible service and Venice by route, show the routes it can offer, and let a small model choose which model does a piece of work.

- **BRD-186** — The library shall list the models a connector or route serves, for LM Studio, Ollama and every OpenAI-compatible connector *(Lekhak feedback TR-RAG-004, added 2026-10-08)* *Screen:* Model routing
  - *Acceptance:* When a developer asks for the models of an LM Studio, Ollama or OpenAI-compatible connector on Model routing, then the model ids that service reports are returned.
- **BRD-187** — Creating a provider from a model name shall take an optional endpoint, so a local runtime on another machine needs no rebuilt route *(Lekhak feedback TR-RAG-005, added 2026-10-08)* *Screen:* Model routing
  - *Acceptance:* When a developer creates a provider for lmstudio/<model> with an endpoint on Model routing, then its requests go to that endpoint.
- **BRD-188** — The library shall choose a model for a piece of work: a small model reads the request and a list of candidate models (each with a tier, notes and cost) and returns one candidate's id and the reason, so a host can show and log the choice *(Chatur feedback TR-RAG-006, added 2026-10-09)* *Screen:* Model routing
  - *Acceptance:* When a developer asks the chooser to pick between candidate models for a request on Model routing, then one candidate's id and the small model's reason are returned.
- **BRD-190** — The library shall take two generic routes, openai-compatible/<model> and anthropic-compatible/<model>, that reach any service at an endpoint the app gives (its Base URL or an @https:// suffix on the route), refuse with a clear message when no endpoint is given, and list models where the service offers /models *(owner report from Lekhak's provider page, added 2026-10-11)* *Screen:* Model routing
  - *Acceptance:* When a developer creates a provider for openai-compatible/<model> or anthropic-compatible/<model> with an endpoint and key on Model routing, then requests reach that endpoint; missing either, it is refused.
- **BRD-191** — The library shall have a venice connector, so venice/<model> reaches https://api.venice.ai/api/v1 with Venice's own system prompt switched off *(owner report from Lekhak's provider page, added 2026-10-11)* *Screen:* Model routing
  - *Acceptance:* When a developer creates a provider for venice/zai-org-glm-5-1 on Model routing, then requests reach Venice with Venice's own system prompt switched off.
- **BRD-192** — The connector catalog shall describe itself for app screens through one public method: per connector its display name, whether it needs a key, whether it needs an endpoint, local or hosted, default endpoint and one example route *(owner report from Lekhak's provider page, added 2026-10-11)* *Screen:* Model routing
  - *Acceptance:* When an app calls LlmConnectorCatalog.Describe() on Model routing, then every connector, venice and both generic routes included, has an example route that resolves to it.
- **BRD-193** — The Anthropic provider shall keep the path of its endpoint, so an Anthropic-compatible service under a path is reached *(owner report from Lekhak's provider page, added 2026-10-11)* *Screen:* Model routing
  - *Acceptance:* When a developer points the Anthropic provider at https://api.z.ai/api/anthropic on Model routing, then messages go to https://api.z.ai/api/anthropic/v1/messages.
- **BRD-194** — A failed LLM call shall carry the provider's error text: the status code, the response body (cut to a safe length) and the provider's own error message, in a typed exception that is still an HttpRequestException, so an app can say why a call failed *(Lekhak feedback TR-RAG-007, added 2026-10-15)* *Screen:* Model routing
  - *Acceptance:* When a service on Model routing answers a chat with 404 and an error message, then the thrown LlmHttpException carries that message, the body and the status.
- **BRD-195** — A reasoning model's thinking text shall reach the app on its own while streaming, apart from the answer, as a thinking event, and a whole reply shall return it in its own field, with the reasoning token count still reported *(Chatur feedback TR-RAG-008, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a reasoning model streams reasoning_content on Model routing, then each fragment arrives as a Thinking event and the TextDelta events hold only the answer.
- **BRD-196** — A thinking block that opens a model's answer shall be taken out of the answer and handed over as thinking text, even when its tags arrive cut across pieces of the stream; the same tag later in the answer is kept *(Chatur feedback TR-RAG-009, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a model on Model routing opens its answer with a `<think>` block, then the block arrives as Thinking events and the answer text holds only the answer.
- **BRD-197** — The Anthropic provider shall send a model's extended-thinking content blocks as thinking text, streamed and whole, ask for thinking when the app sets a reasoning budget or effort, and send the thinking blocks back unchanged on a tool-using turn, as the service requires *(owner request, thinking for every provider, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a recorded Anthropic reply on Model routing carries a thinking block, then Thinking events and LlmResponse.Thinking hold it and the answer text holds only the answer.
- **BRD-198** — The Gemini provider shall send a model's thought parts as thinking text, streamed and whole, ask the service for them when the app sets a reasoning budget or effort, and report the service's thought token count as the reasoning token count *(owner request, thinking for every provider, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a recorded Gemini reply on Model routing carries a thought part, then Thinking holds it, the answer text is clean, and the thought token count is reported.
- **BRD-199** — The Ollama provider shall send the thinking field of its chat reply as thinking text, streamed and whole, map the app's reasoning switch to the service's think setting, and also split a leading think block out of the answer text *(owner request, thinking for every provider, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a recorded Ollama reply on Model routing carries a thinking field or opens with a `<think>` block, then Thinking holds it and the answer text is clean.
- **BRD-200** — The local model provider shall split a think block that opens the model's answer out of the answer, streamed and whole, so a local reasoning model's thinking reaches the app as thinking text *(owner request, thinking for every provider, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a local model on Model routing opens its answer with a `<think>` block, then Thinking holds the block and the answer text holds only the answer.
- **BRD-201** — The ChatGPT subscription provider shall send the reasoning summary its service returns as thinking text, streamed and whole, and report the service's reasoning token count; the raw reasoning stays hidden because the service never sends it *(owner request, thinking for every provider, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a recorded subscription stream on Model routing carries reasoning summary text, then Thinking events hold it, the answer is clean, and the reasoning count is reported.
- **BRD-202** — The AI reference shall name the providers that send thinking text and the ones that cannot, and state the rules every provider keeps: thinking never inside the answer, no Thinking event where there is no thinking, and the event order *(owner request, thinking for every provider, added 2026-10-29)* *Screen:* Model routing
  - *Acceptance:* When a developer reads the thinking section of the AI reference on Model routing, then every built-in provider is listed as sending thinking or not, with the reason.

### Local picture reading

An app reads a picture with a model on the user's own machine, through the same image types a hosted provider takes, so its code is the same for local and hosted. The model only turns the picture into text; checking dates, overlaps and duplicates stays in the app *(owner, 2026-11-05: Sevak reads a screenshot or phone photo of an office calendar into draft tasks, and nothing leaves the laptop; extends BRD-149 to the local provider)*.

- **BRD-203** — TechieRag.Local shall download, check and load a model that reads pictures from Hugging Face the same way it loads text models today (terms, fit check, fingerprint check, then load), with ONNX Runtime GenAI's multimodal processor. The catalogue shall name one that runs on a laptop CPU: Phi-3.5-vision-instruct, `microsoft/Phi-3.5-vision-instruct-onnx`, folder `cpu_and_mobile/cpu-int4-rtn-block-32-acc-level-4` (MIT, about 3.2 GB), pinned to one commit *(owner, added 2026-11-05)* *Screen:* Local picture reading
  - *Acceptance:* When a developer loads the Phi-3.5 vision model on Local picture reading on a CPU-only laptop, then its files download, pass their fingerprints and load.
- **BRD-204** — On a machine with a GPU the catalogue shall name a GPU model that reads pictures: Phi-4-multimodal-instruct, `microsoft/Phi-4-multimodal-instruct-onnx`, folder `gpu/gpu-int4-rtn-block-32` (MIT, about 5.1 GB), pinned to one commit, loaded through an ONNX Runtime GenAI GPU runtime. Asking for it where no GPU runtime is present shall refuse before the download with a message saying so *(owner, added 2026-11-05; which GPU runtime is open, see the Decision Request)* *Screen:* Local picture reading *Deferred 2026-11-19 by the owner (Decision Request decision 1, option C): the graphics-card load waits for a later engine upgrade; the refusal before download stays.*
  - *Acceptance:* When a developer loads the Phi-4 multimodal model on Local picture reading, then it loads with the GPU runtime and refuses before any download without it.
- **BRD-205** — The local provider shall implement `IMultimodalLlmProvider`: a chat turn with one or more `ChatImage` parts shall reach a model that reads pictures, in order with the text, and the answer comes back as text like any other chat *(owner, added 2026-11-05)* *Screen:* Local picture reading
  - *Acceptance:* When a developer on Local picture reading sends a turn with two images to a vision model, then both reach the model and text comes back.
- **BRD-206** — The model catalogue shall say per model whether it reads pictures, for built-in models and for a model named by its Hugging Face repository (read from the model's own configuration), and `SupportsInput(Image)` shall give the same answer for the loaded model *(owner, added 2026-11-05)* *Screen:* Local picture reading
  - *Acceptance:* When a developer on Local picture reading lists the catalogue, then the two vision models say they read pictures and Qwen2.5 0.5B and Phi-3 mini say they do not.
- **BRD-207** — The DevGuide shall have one sample on the local provider: a picture in, text out, with the same `ChatImage` and `ChatContentPart` code a hosted provider takes *(owner, added 2026-11-05)* *Screen:* Local picture reading
  - *Acceptance:* When a developer on Local picture reading runs the DevGuide sample on a picture, then the local model's text description comes back.
- **BRD-208** — A test with one fixed picture of a calendar page, kept in the test fixtures, shall send it to the local vision model and check that the text contains each meeting title and time on that page *(owner, added 2026-11-05)* *Screen:* Local picture reading
  - *Acceptance:* When the calendar-page test runs on Local picture reading, then every meeting title and its time on the fixed picture appears in the model's text.

- **BRD-209** — A local model that does not read pictures, given a chat turn with an image, shall throw a clear error naming the model before any inference; an image is never dropped without notice *(owner, added 2026-11-05; today the template formatter keeps only the text parts)* *Screen:* Local picture reading
  - *Acceptance:* When a developer on Local picture reading sends an image to Phi-3 mini, then the call throws an error naming Phi-3 mini before inference.

- **BRD-305** — An app shall ask a local model directly whether it is downloaded and how many bytes are still to fetch, and download and verify it without loading it into memory, through public calls on `LocalModel`: `IsDownloaded()`, `GetPendingBytes()` and `DownloadAsync(...)`, with the same terms, progress and SHA-256 check as a load *(owner, 2026-12-31; Kal TR-RAG-003)* *Screen:* Local picture reading
  - *Acceptance:* When a developer calls DownloadAsync on Local picture reading, then the files are fetched and checked, the model is not loaded, and IsDownloaded is true.
- **BRD-306** — Loading a local model whose files are already verified shall leave its model folder unchanged: the verified mark (`.techierag-verified`) is written only when a file had to be checked *(owner, 2026-12-31; Kal TR-RAG-005)* *Screen:* Local picture reading
  - *Acceptance:* When a developer loads a verified model again on Local picture reading, then no file in its folder is written, the mark included.

### Local model lifetime

A host can unload or swap a local model while calls are still using it, and the process never crashes.

- **BRD-189** — Disposing a local model provider shall cancel or wait for the calls already inside it, free the native model only once none is left, and make every call that resumes afterwards throw ObjectDisposedException before it touches the model *(Sevak feedback TR-RAG-053, added 2026-10-11)* *Screen:* Local model lifetime
  - *Acceptance:* When a developer disposes a local provider on Local model lifetime while three calls are inside, then each ends with ObjectDisposedException and the model is freed once.

### PostgreSQL end to end

A host offers its users a server database of their own: vectors, conversations and workspaces in one PostgreSQL, proven on a real server in CI.

- **BRD-210** — The PostgreSQL path shall be proven end to end on a real PostgreSQL 18 with pgvector that the test harness starts in Docker: `UsePgVector` for the vectors and the PostgreSQL conversation and workspace stores in the same database, reached through one `UsePostgres(connectionString)` builder call, with `LivePgVectorStoreTests` (BRD-157) and live store tests run in CI, so a host can offer its users a server database of their own *(Sevak feedback TR-RAG-055; Sevak phase 4, BRD-182 to BRD-185; owner, 2026-11-07)* The live tests read their connection string from a settings file beside the tests (a git-ignored `livetests.settings.json` with a committed example), never from an environment variable (owner's rule, 2026-11-07; today `LivePostgresFactAttribute` reads `TechieRagTestPostgres`). *Screen:* PostgreSQL end to end
  - *Acceptance:* When a developer runs the live PostgreSQL tests on PostgreSQL end to end against the harness-started server, then vectors, conversations and workspaces round-trip in one database.

### Host data skill

A host's assistant reads and changes the host's own data in plain words, and every change can be undone.

- **BRD-211** — The library shall offer a host-data skill: a host registers its own entities (name, fields, and handlers to list, read, create, update and delete) and the agent gets one tool set for them, so a host's assistant can read and change the host's data in plain words *(Sevak feedback TR-RAG-056; Sevak BRD-203; owner, 2026-11-07)* *Screen:* Host data skill
  - *Acceptance:* When a developer registers a "task" entity on Host data skill and a user asks for a task, then the create handler runs with the extracted fields.
- **BRD-212** — Every change the host-data skill makes shall come back to the host as a typed change record (entity, id, before, after, the turn that caused it), and the skill shall reverse a record on request through the host's own handlers, so a host can show a card with Undo *(Sevak feedback TR-RAG-057; Sevak BRD-204; owner, 2026-11-07)* *Screen:* Host data skill
  - *Acceptance:* When a developer calls Undo with a change record on Host data skill, then the entity is restored to its "before" state through the host's handler.

### Image generation

Images from a prompt, through the same routing as the chat providers.

- **BRD-213** — The library shall generate images: an `IImageGenerationProvider` with `GenerateImageAsync(prompt, size, options)` returning the image bytes, its media type and the usage, for OpenAI, Gemini and Venice, routed like the chat providers, with no key ever persisted; this re-scopes BRD-161 for images only *(Sevak feedback TR-RAG-058; Sevak BRD-127 and BRD-281; owner, 2026-11-07)* *Screen:* Image generation
  - *Acceptance:* When a developer calls GenerateImageAsync on Image generation with a prompt, a size and a keyed provider, then PNG bytes of that size and the usage come back.
- **BRD-214** — Image generation shall take an `openai-compatible/<model>` route that reaches any service speaking OpenAI's image format at an endpoint the app gives (its Base URL or an `@https://` suffix on the route, as the chat route does), and refuse it with a clear message when no endpoint is given *(owner, 2026-11-08)* *Screen:* Image generation
  - *Acceptance:* When a developer creates openai-compatible/<model> on Image generation with an endpoint and key, then requests reach that endpoint; without an endpoint, it is refused.
- **BRD-215** — Image generation shall take an `azure-openai/<deployment>` route to an Azure OpenAI resource: the resource endpoint is required, the key goes in the `api-key` header, and the library sets the `api-version` *(owner, 2026-11-08)* *Screen:* Image generation
  - *Acceptance:* When a developer creates azure-openai/<deployment> on Image generation with an endpoint and key, then the request reaches that deployment with the api-key header.

### Built-in model JSON

- **BRD-232** — The built-in model shall answer a JSON call on a native build without guidance, whether the build reports it from `SetGuidance` or from making the generator *(REQ-RAG-174, Sevak TR-RAG-067, added 2026-11-28)* *Screen:* Built-in model JSON
  - *Acceptance:* When a developer makes a JSON call on Built-in model JSON on a build without guidance, then the call answers and later calls skip guidance.

### LLM streaming

- **BRD-233** — A tool call cut off at the output limit shall be reported to the caller, never run and never dropped without a word *(REQ-RAG-176, Chatur TR-RAG-010, added 2026-11-28)* *Screen:* LLM streaming
  - *Acceptance:* When a developer streams a call on LLM streaming that stops mid tool call, then Completed has OutputLimitReached true and the IncompleteToolCall.

### Mail actions

- **BRD-234** — A parsed message shall give its decoded HTML part, and a move shall report the target folder's new UID when the server sends `COPYUID` *(REQ-RAG-178, Sevak TR-RAG-066, added 2026-11-28)* *Screen:* Mail actions
  - *Acceptance:* When a developer parses a message and moves it on Mail actions, then Html holds the HTML part and NewUid names the moved message.

### Picture and video models

TechieRag runs picture and video models itself, with no ComfyUI and no separate program (owner, through Jarvis, 2026-12-24 00:50: "Yes, add the line and start the TechieRag run"). Video starts with MiniMax H3, carried as C code inside the package; pictures run on stable-diffusion.cpp, carried the same way. TrStudio will use it through TechieRag.

- **BRD-235** — An app shall ask TechieRag for a picture with one call, `MediaGenerator.GeneratePictureAsync(PictureRequest)`, and get back a PNG file and progress, made in its own process by stable-diffusion.cpp *(owner, 2026-12-24)* *Screen:* Picture and video models
  - *Acceptance:* When a developer calls GeneratePictureAsync on Picture and video models with a prompt, then a PNG is written and progress reported.
- **BRD-236** — An app shall ask TechieRag for a talking clip with one call, `MediaGenerator.GenerateVideoAsync(VideoRequest)`, giving a line of direction, the pictures of the people and their voice samples, and get back an MP4 with sound and progress, made in its own process by the MiniMax H3 engine *(owner, 2026-12-24)* *Screen:* Picture and video models
  - *Acceptance:* When a developer calls GenerateVideoAsync on Picture and video models with pictures and a voice sample, then an MP4 with sound is written.
- **BRD-237** — TechieRag shall download a media model's files from Hugging Face itself, into its own model folder (`<model root>/media/<model>`), signed in when a key is given, resumable, each file checked by size and SHA-256, and a file shared by two folders of the model fetched once *(owner, 2026-12-24)* *Screen:* Picture and video models
  - *Acceptance:* When a developer calls EnsureModelAsync on Picture and video models with a key, then the checked files land in the media folder.
- **BRD-291** — Before any download, TechieRag shall tell an app where a media model's files stand: for each required file its name, its size, whether it is present in the model folder and the bytes still needed, plus the total bytes still needed. Only the file list is fetched from Hugging Face, never a file's content. A file whose size matches is reported as present, which is not a verified check: the SHA-256 check stays in the download of BRD-237, unchanged. This is the file query that options A and B of Decision 9 share; how small files are checked stays the owner's choice there *(added 2026-12-29, owner; TrStudio, Decision 9)* *Screen:* Picture and video models
  - *Acceptance:* When a developer asks for file status on Picture and video models with files complete, missing and partial, then each shows size, presence and bytes needed; nothing downloads.
- **BRD-238** — The picture and video engines shall be carried as source inside TechieRag and built into native libraries by the package's own build, never started as a separate program; their origin, version and licence shall be recorded in the Architecture *(owner, 2026-12-24)* *Screen:* Picture and video models
  - *Acceptance:* When a developer builds TechieRag.Media on a Mac, then both native libraries are built and copied beside the app.
- **BRD-239** — A small test program shall prove both calls on this Mac with real models: one picture from a small picture model, and one talking clip of the first speaking scene of reel-06, through TechieRag's public calls only *(owner, 2026-12-24)* *Screen:* Picture and video models
  - *Acceptance:* When the proof program runs on Picture and video models, then a real picture and a real talking clip are written.
- **BRD-240** — A talking-clip run shall keep memory low by default: the H3 transformer read block by block from disk, one generation at a time per process, and a request refused before any download when it is not valid *(owner, 2026-12-24)* *Screen:* Picture and video models
  - *Acceptance:* When a developer calls GenerateVideoAsync on Picture and video models without a picture, then it fails at once and nothing downloads.
- **BRD-241** — `TechieRag.Media` shall ship as a NuGet package with the other TechieRag packages, at the version the tag sets: a macOS (Apple Silicon) job in both publishing workflows builds its native libraries, packs them under `runtimes/osx-arm64/native` and publishes the package with the others, which stay on Ubuntu; a project that references the package gets the native files beside its program with no step of its own; the pack-time version check covers the package and refuses it without its native files *(owner, through Jarvis, 2026-12-24 10:05, for TrStudio; REQ-FN-072)* *Screen:* Picture and video models
  - *Acceptance:* When a developer references TechieRag.Media from a package folder on Picture and video models, then the native files sit beside the program and MediaGenerator loads them.

The owner, 2026-12-25: "It should be like IMediaGenerator Interface and that media generator interface should have different different implementation and that implementation should be called using a factory method whenever we are using it." BRD-242 to BRD-248 build and prove only with the model files already on the disk (SD-Turbo and MiniMax-H3 under `<model root>/media/`); a required file that is missing stops the run, and nothing is downloaded. Video editing and a second family of video model are in the Architecture's roadmap (§3.3) and on the decision page; their requirements come with a later amendment.

- **BRD-242** — `TechieRag.Media` shall describe every media model through one interface, `IMediaGenerator`: one generator stands for one model and describes itself (its route, the kinds of input it takes, what it gives out: picture, video, sound; its limits, its platform, its files with their source and revision, its engine), and it has one call, `GenerateAsync(input, progress, cancellation)`. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* *Screen:* Picture and video models
  - *Acceptance:* When a developer asks a generator on Picture and video models to describe itself, then route, inputs, outputs, limits, platform, files with source and revision, and engine come back.
- **BRD-243** — Each kind of work shall have its own input type: a picture from text; a clip from text; a clip from a picture; a talking clip from pictures and voices. A later kind (first and last frame, video to video, sound as a guide) is a further input type and changes nothing in `IMediaGenerator`. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* *Screen:* Picture and video models
  - *Acceptance:* When a developer on Picture and video models passes each of the four input types through `GenerateAsync`, then a generator that takes it accepts it.
- **BRD-244** — `MediaGeneratorFactory.CreateForModel(route, options)`, in the style of `ImageGenerationProviderFactory.CreateForModel`, shall return the implementation for a route; an app shall be able to register an implementation of its own; an unknown route shall be refused with the list of the known ones. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* *Screen:* Picture and video models
  - *Acceptance:* When an app on Picture and video models registers its own generator, then the factory returns it for its route; an unknown route is refused listing the known ones.
- **BRD-245** — Two implementations shall be made by moving today's code: one for the picture engine (stable-diffusion.cpp), one for the H3 engine. Each holds its own checks of its input; the frame grid and the low-memory choice belong to the H3 one. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* *Screen:* Picture and video models
  - *Acceptance:* When a developer on Picture and video models asks the factory for `sd-turbo` and `MiniMax-H3`, then each implementation checks its own input and writes its file.
- **BRD-246** — `MediaGenerator` shall stay as published: every public type, member, default and signature is kept, and its calls pass the work to the factory. Proven twice: by a comparison of the public surface with the published package, and by a small program built against the published package that runs unchanged with the new build. Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* *Screen:* Picture and video models
  - *Acceptance:* When a program built against the published package runs on the new build of Picture and video models, then it runs unchanged and the public surface matches.
- **BRD-247** — A request shall be refused before any download, each with a message that names what is supported: a model the engine does not know; an input the model does not take; more reference files than the engine allows; a voice outside the allowed length; a platform that is not supported. The limits as the code holds them today, for H3: at most nine pictures, at most three voices and at most twelve reference files in total; each voice 2 to 15 seconds, and 15 seconds together *(limit amended 2026-12-26, owner's answer A to Decision 10)*. Today `GenerateVideoAsync` sends every model marked `TalkingVideo` to the H3 engine (`MediaGenerator.cs`, `ValidateVideo` and the call after it). Built and proven only with the model files already on the disk; a missing required file stops the run *(owner, 2026-12-25)* *Screen:* Picture and video models
  - *Acceptance:* When a developer on Picture and video models makes each refused request against the stand-in download server, then each refusal names what is supported and nothing downloads.
- **BRD-248** — A clip shall count as proven only when its spoken words are checked, through TechieRag's own `ISpeechToText`: a local implementation, an adapter for the speech check service on this machine and part of this work, whose address stands in the local test settings file. The result shows the line asked for beside the transcript, with times where the service gives them; sound that was not asked for (a tone, music) is checked apart from the words; missing times or disputed words are marked unresolved, never passed. The scene of 24 December is made again through the factory and checked so. A cancel during a picture run reaches the engine (today the bridge in `native/sd` drops the callback's answer), or the result says that the running step had to end first. Built and proven only with the model files already on the disk; a missing required file stops the run. Proof (owner, 2026-12-25): "When the scene of 24 December is made again through the factory, from both saved pictures, the direction and the voice sample, then a local implementation of ISpeechToText sends the clip's sound to the speech check service on this machine, whose address stands in the local test settings, in Hindi and with timed pieces; the words asked for stand beside the transcript with their times; unwanted music and tones are checked on their own; missing evidence or disputed words stay unresolved and prevent a pass; confirmed wrong words or unwanted sound count as failures; cancelling during a picture is proven on its own." *(owner, 2026-12-25)* *Screen:* Picture and video models
  - *Acceptance:* When the 24 December scene is remade through the factory on Picture and video models, then its words, times and unwanted sound are checked as the proof sentence says.

- **BRD-303** — The picture and talking-video engines shall run in a Mac Catalyst app on an Apple-silicon Mac as they do in a macOS app: the same Mac, the same libraries and the same calls (`GeneratePictureAsync`, `GenerateVideoAsync`); an Intel Mac and other systems are still refused before any download *(owner, 2026-12-31; TrStudio TR-RAG-012)* *Screen:* Picture and video models
  - *Acceptance:* When a developer asks for a picture or a shot on Picture and video models from a Mac Catalyst app on Apple silicon, then it is not refused.
- **BRD-304** — A media model whose files are all in its folder at their sizes shall be used as it is, with nothing sent out: the folder is checked against a kept file list (for a built-in model at its pinned revision the list the library carries; for any other model the one written after a complete download, trusted only when its stored checksum shows it whole). Hugging Face is asked only when a file is missing or of another size *(owner, 2026-12-31; TrStudio TR-RAG-013)* *Screen:* Picture and video models
  - *Acceptance:* When a developer makes a picture on Picture and video models with every model file on the Mac and no network, then nothing is requested.

### Terminal sessions

The owner, 2026-12-29: a separate terminal window controlled from chat in Chatur and Sevak, to run a program such as codex, see whether it is still running, read its messages and answer. This phase builds the shared package `TechieRag.Terminals` only; each app adds its own visible window, chat wiring and approval screens in its own run. No Codex App Server integration in this version.

- **BRD-292** — `TechieRag.Terminals` shall be a NuGet package of its own that exposes its tools through the core `IToolHandler` contract; `TechieRag` and `TechieRag.Agents` shall gain no terminal or desktop dependency *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When a developer packs TechieRag.Terminals on Terminal sessions, then it references only the core package, and neither TechieRag nor TechieRag.Agents references terminal code.
- **BRD-293** — From inside a Mac Catalyst app, the package shall launch an interactive program with a controlling pseudoterminal, the program and each argument passed separately, and receive its output and send it input. A macOS console test alone does not prove this *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When the Catalyst proof app opens the test program on Terminal sessions, then the program's own terminal is the pseudoterminal, its output arrives and the input sent reaches it.
- **BRD-294** — On Windows the same interface shall run on ConPTY, reading the output to the end while the session shuts down so that closing never hangs; it is checked on the Windows laptop *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When the proof runs on the Windows laptop on Terminal sessions, then a program opens on ConPTY, answers input and closes without hanging.
- **BRD-295** — The host shall keep sessions across chat turns, each with a unique id apart from its name, and record its program, arguments, working folder, size, process id, start time, last output time and state. The state tells a live session, the end of the launched process with its exit code, a failure to start and a closed session apart; a shell outlives the commands typed into it; only an exit code actually observed is reported; several sessions run at once *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When one of two sessions exits 3 on Terminal sessions, then the list shows it ended with 3 beside a live one; a missing program fails without exit code.
- **BRD-296** — Terminal bytes shall stream to the host's local window, never to the model. The package shall keep a bounded, numbered history read from a cursor, reporting when the cursor fell out of it, and shall interpret terminal controls to rebuild the current screen: cursor moves, overwritten text, UTF-8 characters split across reads and the alternate screen. Chat gets plain text only *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When the test program redraws a full screen on Terminal sessions, then a read returns the final screen as plain text; a cursor older than the history reports the loss.
- **BRD-297** — A session shall take text, Return, the arrow keys, Escape and Ctrl+C, and shall resize. Interrupting is separate from closing; closing ends only the owned session and its children; resources are released on exit, cancellation and failure; the last output and the exit result stay for a final read *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When a session is resized, interrupted, closed with a child running on Terminal sessions, then it sees the size, survives interrupts, ends with only its child, keeping screen and result.
- **BRD-298** — The host shall be told of new output, of the end of the program and of a possible request for input: a prompt on the screen is evidence of a possible wait, silence alone proves nothing, and the lines concerned are handed over for the owner. A wait shall end on exit, on new output or on a given text, with a time limit; cancelling a wait leaves the session alive *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When the test program prompts without a newline on Terminal sessions, then the host gets the prompt line, a wait for it ends, a cancelled wait leaves the session live.
- **BRD-299** — The package shall expose `terminal_open`, `terminal_list`, `terminal_read`, `terminal_type`, `terminal_wait`, `terminal_interrupt` and `terminal_close`. The host supplies the account and the project or workspace, never the model; a host lists, reads and controls only the sessions it opened in that scope; nothing attaches by process id or window title *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When a fake caller drives the seven tools on Terminal sessions, then each works in its own scope, and a session id from another account is refused as unknown.
- **BRD-300** — The tools shall be off by default, and every operation shall be approved through the host before it acts: a launch shows the exact program, arguments and folder; input shows the exact text or keys. A working folder is not a sandbox. Host restrictions hold inside an interactive shell; output is untrusted data; the agent never grants a permission or answers a password prompt; when the owner types or the prompt changes, pending agent input is dropped and needs fresh approval *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When an agent types on Terminal sessions after owner typing, a prompt change, or a password or permission prompt, then nothing is sent; approval or the owner is needed again.
- **BRD-301** — Secrets shall be filtered from every result bound for the model and from logs, and raw terminal bytes shall never reach the model *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When the test program prints an API key and a password on Terminal sessions, then every tool result and log line shows them masked.
- **BRD-302** — The locally packed package shall be proven from a clean Mac Catalyst test app in this repository, with a deterministic interactive test program: a known exit code, a prompt without a newline and its answer, live output, a full-screen redraw, resize, interruption, close with a child running, two sessions at once, access denied across accounts, secret filtering and the owner taking over; the tools are tested with a fake caller. The package and the packages it needs stay in a project-local ignored feed for the Chatur and Sevak runs. If codex is installed, its first screen is checked in an isolated test profile without the owner's account, settings or a model call, and reported apart *(owner, 2026-12-29)* *Screen:* Terminal sessions
  - *Acceptance:* When the Catalyst proof app built from the local feed runs on Terminal sessions, then all eleven checks pass and their evidence is kept.

### Local packages

- **BRD-307** — One command in this repository, run on the Mac mini, shall make all nine TechieRag packages from the code as it stands, the native files of Media and Local included, and print the version, the time it took and the folder. Native parts that did not change are not compiled again. Windows cannot compile the Mac native parts, so the packages are made on the Mac *(owner, 2026-12-31: "why can't we use the TechieRag in our application local code ... so that the development doesn't stop")* *Screen:* Local packages
  - *Acceptance:* When a developer runs `bash pack-local.sh` on the Mac mini, then nine packages appear in `nupkg/local`, Media and Local carrying their native files, and the version, time and folder are printed.
- **BRD-308** — All packages of one local build shall carry one shared version ending in `-local.N`, higher than the last published version and never used twice; the packages go into one git-ignored folder, and the command keeps the last two local versions, removing older ones it made itself from that folder and from this machine's package store, touching no other package and no published version *(owner, 2026-12-31)* *Screen:* Local packages
  - *Acceptance:* When the command runs three times, then the three versions rise, each is above the published one, and only the last two remain in the folder and the package store.
- **BRD-309** — A build that uses a local TechieRag package shall not rewrite the help pages an app keeps in git (`.techierag`, `.codex`, `.claude`, `.opencode`); with a published package they are written as today, and TechieRag's own release on GitHub is unchanged. Proven by a small test app outside the repository taking Core alone, Media and Local, finding the native files of both *(owner, 2026-12-31)* *Screen:* Local packages
  - *Acceptance:* When a test app outside the repository builds against the local packages, then no help page is written and the Media and Local native files are in its output; with a published package the help pages are written.

## 5. Development status

Written by the status gate after every build, verify and handoff; not by hand.

**Snapshot as of 2026-12-31.** Live per-requirement status: `PROJECT-STATUS.md` and the Requirements Status table in `docs/TechieRag-P3-Checklist.md`.

| Screen | Requirements | Verified | Open | Status |
|---|---|---|---|---|
| RAG / AI requirements | 16 | 16 | 0 | Done |
| Local model fit check | 1 | 1 | 0 | Done |
| Model routing | 8 | 8 | 0 | Done |
| Local model lifetime | 1 | 1 | 0 | Done |
| LLM streaming | 9 | 9 | 0 | Done |
| Local picture reading (`LocalModel`, `LocalLlmProvider` as `IMultimodalLlmProvider`, `ChatImage`, `ChatContentPart`) | 6 | 6 | 0 | Done |
| Host data skill (`HostDataSkill`, `IHostEntity`, `HostDataChange`) | 2 | 2 | 0 | Done |
| Image generation (`IImageGenerationProvider`, `GenerateImageAsync`) | 3 | 2 | 1 | Partial |
| Built-in model JSON | 1 | 1 | 0 | Done |
| Mail actions | 1 | 1 | 0 | Done |
| Picture and video models (`MediaGenerator`, `PictureRequest`, `VideoRequest`, `MediaProgress`, `MediaResult`, package `TechieRag.Media`) | 15 | 11 | 4 | Partial |
| Terminal sessions (`TerminalHost`, `TerminalSession`, `TerminalToolHandler`, `ITerminalAuthorizer`, `TerminalScope` (package `TechieRag.Terminals`)`) | 14 | 13 | 1 | Partial |

## 6. Where the rest lives

| What | Where |
|---|---|
| Scope, users and roles, the context diagram | [phase 1 BRD](TechieRag-BRD.md) |
| Non-functional requirements for the whole library | [phase 1 BRD](TechieRag-BRD.md) |
| Constraints, assumptions and risks | [phase 1 BRD](TechieRag-BRD.md) |
| Every phase, its screens and its BRD range | [TechieRag-Phases.md](TechieRag-Phases.md) |
| This phase's work list | [TechieRag-P3-Checklist.md](TechieRag-P3-Checklist.md) |
| The defects these items answer | `Sevak/docs/Sevak-TechieRag-Feedback.md` (Sevak repository) |
