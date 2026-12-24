# TechieRag release notes

Paste the section for a release into its GitHub Release when you publish it. All packages ship together at one version: five up to 1.2.0 (TechieRag, TechieRag.Embedded, TechieRag.Telemetry, TechieRag.Local, TechieRag.Agents), seven from 1.3.0 (adding TechieRag.PgVector and TechieRag.Qdrant). The newest release is first.

## New in the next release

### New

- **Pictures and talking video made by TechieRag itself** (REQ-RAG-179 to REQ-RAG-184, owner 2026-12-24, for TrStudio). New project `TechieRag.Media`: `MediaGenerator.GeneratePictureAsync(PictureRequest)` writes a PNG (stable-diffusion.cpp, SD-Turbo by default) and `GenerateVideoAsync(VideoRequest)` writes a talking MP4 with sound from pictures, a line and voice samples (MiniMax H3 through antirez/h3.c). Both engines are carried as source and built by the project's own build; no ComfyUI and no separate model program. Model files download from Hugging Face into `<model root>/media/<model>`, signed in when a key is given. macOS on Apple Silicon. Not packed to NuGet in this release: reference the project.

## 1.3.0

All seven packages are set to 1.3.0 in their project files: TechieRag, TechieRag.Embedded, TechieRag.Telemetry, TechieRag.Agents, TechieRag.Local, and two new ones, TechieRag.PgVector and TechieRag.Qdrant. It follows 1.2.0, which was published from the section headed 1.1.10 below. The published version still comes from the tag (`publish-nuget.yml`, which now packs all seven). A minor version, not a patch: an app that uses PostgreSQL or Qdrant must add a package (see "Behaviour, stated plainly").

### New

- **bge-m3 with 8-bit weights for bulk ingest** (REQ-RAG-165, Sevak TR-RAG-065). `EmbeddedModel.BgeM3Int8` (`UseEmbedded(EmbeddedModel.BgeM3Int8)`) is bge-m3's own graph with its weights stored as 8-bit integers: the same 1024 dimensions, languages and tokenizer, a 0.6 GB download instead of 2.3 GB, pinned to one commit of `Xenova/bge-m3` (MIT). Where the time went: ONNX Runtime's profiler puts 88 percent of each chunk in 32-bit float matrix multiplication; tokenizing, pooling, thread count and denormal handling were measured and are not the cause, and batching chunks into one padded pass was slower. Before and after, same input (34 chunks of 500 characters, about 128 tokens each, one at a time as ingestion embeds them, five alternating rounds, median per chunk, Intel Core i5-11300H): **bge-m3 962 ms, bge-m3-int8 360 ms under WSL; 1,186 ms and 388 ms on Windows**. Its vectors are about 0.98 cosine to bge-m3's and nine in ten nearest neighbours agree; a Hindi question still finds the English passage that answers it. bge-m3 stays the default.
- **Model list with price, data handling and reasoning** (REQ-RAG-166, Lekhak TR-RAG-011). `LlmProviderFactory.ListModelDetailsAsync(route or connector, apiKey, endpoint?)` returns `LlmModelDetails` per model: `InputPricePerMillionUsd`, `OutputPricePerMillionUsd`, `DataHandling` (`NotKnown`, `RunsItself`, `PassesOn`, `Local`) and `SupportsReasoning`, each empty when the service says nothing. Venice publishes all three, OpenRouter the price and reasoning; LM Studio and Ollama models are `Local`.
- **Metadata filter in search** (REQ-RAG-169, TrStudio TR-RAG-003). `SearchOptions.MetadataFilter` keeps only chunks whose metadata carries the given text values. The SQLite and PostgreSQL stores apply it in their own query, so a small owner's chunks are found even when another owner's are closer; other stores widen their candidate set until they have enough. New default interface member `IVectorStore.SearchMatchingAsync`.
- **`EmbeddingUnavailableException`** (REQ-RAG-170, TrStudio TR-RAG-004). A stopped or unreachable embedding service, or one that times out, now throws this `HttpRequestException` subclass from every built-in HTTP embedding provider, so a host can fall back without catching every HTTP error.
- **Exact counts, sources and abstention** (REQ-RAG-172, MyDiary TR-RAG-001). `ITechieRag.FindMatchesAsync(query, MatchOptions)` returns every document with a chunk at or above a score, counted by the library (`MatchReport`). `AskWithEvidenceAsync(question, EvidenceAskOptions)` answers from those matches with the exact count in the prompt and sets `RagResponse.Matches`, or withholds the answer (`RagResponse.Abstained`) without calling a model when nothing matches. No tool call is involved, so it works on `TechieRag.Local` (tested with Qwen2.5 0.5B).

### Fixed

- **`UseSqliteVec("Data Source=app.db")` opens app.db** (REQ-RAG-167, TrStudio TR-RAG-005). The builder wrapped a connection string in a second `Data Source=` and the first call failed with `SQLite Error 14: 'unable to open database file'`. A bare path works as before. The AI reference now names the argument, the two tables (`Documents`, `Chunks`) and the managed cosine scan; there is no vec extension.
- **The AI reference shows the shipped ingestion signatures** (REQ-RAG-171, TrStudio TR-RAG-002): `IngestTextAsync(text, documentName, Dictionary<string, object>? metadata)` returning `Task<string>`, and `IngestAsync` / `IngestDirectoryAsync` with their real return types.
- **An embedded-model folder of bge-m3-int8 files is named for that model**, so its vectors are never stamped as bge-m3's (REQ-RAG-165).

### Behaviour, stated plainly

- **PostgreSQL and Qdrant moved out of the core package** (REQ-RAG-168, TrStudio TR-RAG-006). An app that uses `UsePgVector`, `UsePostgres`, `WithPersistence(StoreProvider.Postgres)` or the PostgreSQL store classes must add `TechieRag.PgVector`; one that uses `UseQdrant` or `QdrantStore` must add `TechieRag.Qdrant`, at the same version as TechieRag. Nothing else changes: namespaces, class names, builder calls and configuration keys are the same, and the builder finds the package by name. Without the package, `Build()` throws `InvalidOperationException` naming it. An app that uses only SQLite no longer carries Npgsql, Pgvector, Qdrant.Client, three gRPC libraries or Azure.AI.OpenAI (8 files, about 4 MB). **Sevak uses `UsePostgres` and must add `TechieRag.PgVector`.**
- **`AzureOpenAIEmbeddingProvider` speaks HTTP itself**, sending the request the Azure SDK sent (`api-version` 2024-10-21, key in `api-key`). Its constructor taking the SDK's `EmbeddingClient` is removed with the SDK; use the endpoint, key and deployment constructor.
- **A bge-m3 corpus reads as stale under bge-m3-int8.** The model name is part of `EmbeddingSignature`; switching models means embedding the corpus again (`DetectStaleEmbeddingsAsync` lists it). Nothing switches unless the host asks for `EmbeddedModel.BgeM3Int8`.
- **An `ITechieRag` implementation that does not override `SearchAsync(string, SearchOptions, CancellationToken)` throws `NotSupportedException` when `SearchOptions.MetadataFilter` is set**, rather than return unfiltered results. Without a filter nothing changes.
- **A stopped Ollama or LM Studio now throws `EmbeddingUnavailableException`** where it threw `HttpRequestException`; it is a subclass, so existing `catch (HttpRequestException)` blocks still catch it. The message text is unchanged.
- **Intel Macs:** the built-in model and the embedded models still do not run there: neither ONNX Runtime GenAI 0.16.0 nor ONNX Runtime 1.30.0 ships an osx-x64 build (MyDiary TR-RAG-003). By the owner's decision of 2026-11-19 no second engine is added for them.
- **No `net9.0` target was added** to TechieRag.Local or TechieRag.Embedded (MyDiary TR-RAG-002): .NET 9 reached end of support on 10 November 2026.

### For maintainers

- Both publish workflows restore, build and pack `src/TechieRag.PgVector` and `src/TechieRag.Qdrant`, and the version check covers seven packages.
- The live tests for the 8-bit model run where both models are staged in `~/.cache/techierag-models/bge-m3` and `~/.cache/techierag-models/bge-m3-int8`; they skip elsewhere.

## 1.1.10 (published as 1.2.0)

All five packages are set to 1.1.10 in their project files. 1.1.9 was never published, but Sevak already built against it, so these fixes take a new number: a package cache never mixes up the two. The published version still comes from the tag (`publish-nuget.yml`).

### Fixed

- **Claude models that refuse sampling options no longer fail** (REQ-RAG-158, Sevak TR-RAG-063). `AnthropicLlmProvider` sent `temperature` and `top_p` whenever they were set, and current Claude models (Fable, Mythos, Opus 4.7 and later, every generation-5 model such as `claude-sonnet-5-5`) answered with HTTP 400 "temperature is deprecated for this model", alone or inside `AgentLoopRunner`. The provider now leaves them out for those models and still sends them to models that take them. A model the rule does not know that refuses one anyway gets the call sent once more without them, and is remembered. One `LlmCompletionOptions` now works for every provider.
- **A tool request a model writes as text is run, not returned as the answer** (REQ-RAG-159, Sevak TR-RAG-062). A local model such as Phi-3 mini that wrote `{"name": "rag-search", "arguments": {...}}` as its answer ended `AgentLoopRunner` after one turn, with the request as `Content`. The loop now reads a request written as bare JSON, in a code fence or in `<tool_call>` tags, when it names one of the loop's tools, and runs it through the same tool handler, iteration limit and guardrails as a structured call. The streaming loop holds such text back, so it is never shown as answer text.
- **The host-data tools describe each entity once** (REQ-RAG-160, Sevak TR-RAG-061). Every one of the five tools repeated every entity and its fields, so 15 entities made a 7,805-token prompt that a 4,096-token local model refused (`LocalPromptTooLongException`). The entities are now described in the first tool only: the same 15 entities take about a third of the space and fit.
- **A PostgreSQL search returns every stored chunk** (REQ-RAG-161, Sevak TR-RAG-060). `PgVectorStore` built an IVFFlat index on the empty table at start-up, so a search over N chunks returned some, one or none of them (on PostgreSQL 18 with pgvector 0.8.6: 2 of 50, and 0 of 2). The index is now HNSW, each search widens `hnsw.ef_search` to topK and, on pgvector 0.8.0 or later, uses the strict-order iterative scan, so a filtered search still finds its document's chunks. Sevak's `ivfflat.probes` connection option can go.
- **Current Claude models have their prices, and a model with no price is "price not known", never $0** (REQ-RAG-164, Sevak TR-RAG-064). The token tracker's table had no current Claude model and priced any model it did not know at $0, so a host's spend read $0.00 and a cost budget never warned. The table now carries every model on Anthropic's pricing page (https://platform.claude.com/docs/en/about-claude/pricing, read 2026-11-13), from Claude Fable 5.2 to Claude Haiku 4.5, including Haiku 5.5's higher price for prompts over 100,000 tokens. Two old entries were wrong and are corrected: Claude Opus 4.6 is $5 / $25 (was $15 / $75) and Claude Haiku 4.5 is $1 / $5 (was $0.80 / $4).
- **The embedded model's "downloaded" flag and folder name the folder the model runs from** (REQ-RAG-163, AstroLyfe TR-RAG-001). `EmbeddedEmbeddingProvider.IsModelDownloaded()` said false, and `GetModelDirectory()` named an empty `<ModelRoot>/bge-m3`, while the model ran from a folder the host gave the provider or from an older version's copy. Both now answer for the folder the model actually loaded from.

### New

- **`HostDataSkill.OfferEntities(names)` and `BeginTurn(turnId, names)`** (REQ-RAG-160) offer only the entities a turn needs; the tools then name only those, a call naming another is refused with the new code `HostDataMessageCodes.EntityNotOffered`, and `OfferedEntities` lists them. `null` offers all of them again.
- **Token usage by day and by month, kept across restarts** (REQ-RAG-162, Sevak TR-RAG-059). `ITokenTracker.GetUsageBetween(fromUtc, toUtc)`, `GetUsageByDay(firstDay, lastDay, timeZone)` and `GetUsageByMonth(firstDay, lastDay, timeZone)`. With `WithPersistence` every usage is also written to a `TrTokenUsage` table in the same database (`SqliteTokenUsageLog`, `PostgresTokenUsageLog`), so "today" and "this month" include usage from before a restart. `ITokenUsageLog` and `WithTokenUsageLog(log)` take any other store; `UsageTracking.PersistUsage = false` keeps usage in the session only; `TokenUsageTracker.OnUsageLogFailed` reports a write the log refused.
- **`EmbeddedEmbeddingProvider.ModelDirectory` and `IsLoaded`, and `EmbeddedModel.GetLoadDirectory()`** (REQ-RAG-163).
- **"Price not known"** (REQ-RAG-164): `TokenUsage.IsPriceKnown`; `TokenUsageSummary.UnpricedOperationCount`, `UnpricedTokens`, `UnpricedModels` and `IsCostComplete`; `BudgetStatus.IsCostIncomplete`; `TokenUsageTracker.OnPriceNotKnown` and `TryGetPricing(model, out pricing)`. `ModelPricing` takes a long-prompt price (`LongPromptThresholdTokens`, `LongPromptInputPerMillionUsd`, `LongPromptOutputPerMillionUsd`).

### Behaviour, stated plainly

- **`host_data_create`, `_read`, `_update` and `_delete` no longer list the entities' fields in their own descriptions**; they point to the first tool (`host_data_list` when any entity offers list). Code that read a field list from one of those descriptions should read the first tool's.
- **The first start on an existing PostgreSQL database rebuilds the vector index.** An IVFFlat `IdxChunksEmbedding` is dropped and built again as HNSW, with a logged warning; on a large table this takes time once.
- **`WithPersistence` now also creates the `TrTokenUsage` table** and writes one row per model call. Set `UsageTracking.PersistUsage = false` to keep the old behaviour. Usage before 1.1.10 was never stored, so ranges start at the upgrade.
- **`EmbeddedEmbeddingProvider.GetModelDirectory()` can now return a folder other than `<ModelRoot>/<model>`**: the one the model loaded from. Use `EmbeddedModel.GetModelDirectory()` for the folder a download writes to.
- **A price key no longer prices another version of the model.** It still matches a dated, Vertex or Bedrock id and a revision such as `-002`, but not an id that goes on with another version number: `claude-opus-5` does not price `claude-opus-5-7`, and a configured key `llama` no longer prices `llama3.1`. Such a model is now "price not known"; add its own key. When several keys fit, the longest wins (before, the first one found).
- **A usage with no known price** keeps a cost of 0 but now has `IsPriceKnown = false` and is counted in `UnpricedOperationCount`. Code that treated a cost of 0 as free should read `IsPriceKnown`.
- **A custom `ITokenTracker` keeps compiling**: the three range methods are default interface members that throw `NotSupportedException`.

## 1.1.9

All five packages are set to 1.1.9 in their project files. The published version still comes from the tag (`publish-nuget.yml`).

### New

- **A host-data skill** (REQ-RAG-153, Sevak TR-RAG-056). `HostDataSkill` (namespace `TechieRag.Agentic.HostData`) lets a host register its own entities. Each entity has a name, fields (`HostEntityField`: text, number, true/false, date, date and time, or a choice) and handlers to list, read, create, update and delete. You can implement `IHostEntity`, or build one from delegates with `HostEntity`. The agent gets one tool set for all entities, whatever their number: `host_data_list`, `_read`, `_create`, `_update` and `_delete`. Each tool takes an `entity` argument. The skill checks the model's fields against the entity before a host handler runs, and sends a mismatch back to the model as a failed tool result it can fix. Each failure also carries a `HostDataMessageCodes` code for the trace. The skill is an `IToolHandler`, so it works with `AgentLoopRunner`, flows, `CompositeToolHandler`, guardrails and, through `TechieRag.Agents`, a Microsoft Agent Framework agent.
- **Typed change records with Undo** (REQ-RAG-154, Sevak TR-RAG-057). Every create, update and delete the skill makes returns a `HostDataChange`: entity, id, kind, `Before`, `After`, the turn that caused it (`BeginTurn(turnId)`) and the tool call. The host gets each record in three places: the awaited `HostDataSkillOptions.OnChangeAsync` (store it before the turn goes on), the `ChangeRecorded` event, and `TurnChanges`. `UndoAsync(change)` reverses a record through the host's own handlers. An update gets its "before" values back through the update handler, a create is deleted, and a delete is created again. The record is plain data, so a host can store it as JSON and undo it later.
- **Image generation** (REQ-RAG-155, Sevak TR-RAG-058; re-scopes BRD-161 for images only). `IImageGenerationProvider.GenerateImageAsync(prompt, size, options)` returns `GeneratedImage`: the bytes, the media type and the pixel size (both read from the bytes) and `ImageGenerationUsage`. Shipped for OpenAI (`gpt-image-1` by default, PNG, token usage), Gemini (`gemini-2.5-flash-image` through `generateContent`, token usage) and Venice (`venice-sd35` by default, PNG at the asked width and height, image count only because Venice reports no tokens). The providers are in the namespace `TechieRag.ImageGeneration`. Create one from a route the way chat providers are created: `ImageGenerationProviderFactory.CreateForModel("openai/gpt-image-1", apiKey)`. The provider holds the key in memory and sends it only in a request header, never in a URL, a log or a file. A size the model does not make is refused before any request.
- **Two more image routes** (REQ-RAG-156, REQ-RAG-157). `openai-compatible/<model>` reaches any service that speaks OpenAI's image format, and `azure-openai/<deployment>` (`AzureOpenAIImageGenerationProvider`) reaches an Azure OpenAI deployment, sending the key in the `api-key` header with `api-version` 2025-04-01-preview by default. Both need an endpoint, given as the `endpoint` argument or an `@https://` suffix on the route, and are refused without one.
- **One call for a PostgreSQL database of your own** (REQ-RAG-152, Sevak TR-RAG-055). `TechieRagBuilder.UsePostgres(connectionString)` puts the vectors (`PgVectorStore`), the conversations and the workspaces in one PostgreSQL database. It is proven end to end on a real PostgreSQL 18 with pgvector, in CI too (`.github/workflows/live-postgres.yml`).

### Fixed

- **PostgreSQL stores starting together on a new database no longer fail.** Before, two `PgVectorStore`s (or the PostgreSQL conversation and workspace stores) initialising at the same moment could fail with `23505 duplicate key value violates unique constraint "pg_type_typname_nsp_index"`. This happened in one process or across several, for example two copies of an app starting together. Each store now holds a PostgreSQL advisory lock while it creates its tables.

### For maintainers

- **The live PostgreSQL tests read a settings file, never an environment variable.** `bash tests/TechieRag.Tests/livetests/start-postgres.sh` starts PostgreSQL 18 + pgvector in Docker with a new password each time. It writes the connection string into the git-ignored `tests/TechieRag.Tests/livetests.settings.json`, and `stop-postgres.sh` removes it again. `TechieRagTestPostgres` is no longer read. The live image tests read their keys from the same file (`ImageGeneration:OpenAIKey`, `GeminiKey`, `VeniceKey`; see `livetests.settings.example.json`) and skip when a key is absent.

## Next release after 1.1.7

### Behaviour, stated plainly

- **Thinking text no longer lands in the answer** (REQ-RAG-138, Chatur TR-RAG-009). On OpenAI-style services, a `<think>…</think>` block that opens a model's answer (OpenCode Go's minimax-m3, for example) is taken out of `LlmResponse.Content` and out of the `TextDelta` events and handed over as thinking instead. A `<think>` later in the answer is kept. Code that stripped the block itself still works; it simply finds nothing to strip.
- **`LlmStreamEventKind` has a new last member, `Thinking`.** A `switch` that sends every value other than `TextDelta` and `ToolCall` to a `default:` branch meant for `Completed` must now name `Completed`, or it will read a thinking event as the end of the stream. The existing members keep their numeric values.

### New

- **Thinking events while streaming** (REQ-RAG-137, Chatur TR-RAG-008). `ChatStreamEventsAsync` yields `LlmStreamEventKind.Thinking` events (`LlmStreamEvent.FromThinking`) for the `reasoning_content` or `reasoning` fragments a reasoning model sends before its answer, on `OpenAICompatible`, LM Studio and Azure AI Foundry. `ChatAsync` returns the same text in the new `LlmResponse.Thinking`. The reasoning token count stays on `Usage.ReasoningTokens`. `ChatStreamAsync` still yields the answer only. In TechieRag.Agents, `LlmProviderChatClient` maps thinking to `TextReasoningContent`. 
- **Thinking on every built-in provider** (REQ-RAG-139 to REQ-RAG-144). Anthropic sends its `thinking` blocks, Gemini its `thought` parts (with `thoughtsTokenCount` as `ReasoningTokens`), Ollama its `thinking` field and a leading `<think>` block, the local model a leading `<think>` block (with tools too), and the ChatGPT subscription its reasoning summary (with `reasoning_tokens`). Anthropic, Gemini, Ollama and the subscription only think when the call sets `MaxReasoningTokens` or `ReasoningEffort`; `DisableReasoning` now also reaches Gemini (`thinkingBudget: 0`) and Ollama (`think: false`).
- **`ChatMessage.ProviderState`, `LlmResponse.ProviderState` and `LlmStreamEvent.ProviderState`** (REQ-RAG-139), with a new `FromCompleted` overload. An opaque string the provider needs back on the next call: Anthropic keeps a turn's signed thinking blocks there, because its service refuses a tool-use turn with thinking on when they are missing. `ToChatMessage()` and `AgentLoopRunner` carry it; a host that stores and rebuilds conversations should keep it too.

### Behaviour, stated plainly (thinking on every provider)

- **Gemini `OutputTokens` now includes thinking tokens** when the model thinks, the same as on the OpenAI-style services; before, they were not counted at all.
- **Anthropic with thinking on leaves out `temperature` and `top_p`**, which the service refuses while it thinks, and raises `max_tokens` above the thinking budget when it is lower.

The call example and the per-provider table are in the AI reference section "Thinking text from reasoning models".

## Next release after 1.1.5

### Behaviour, stated plainly

- **A failed LLM call now says why** (REQ-RAG-134, Lekhak TR-RAG-007). Chats, streams, `ListModelsAsync` and the OpenAI-compatible speech calls throw the new `LlmHttpException` on a non-success status. It is still an `HttpRequestException`. It carries `StatusCode`, `ResponseBody` (cut to 4000 characters) and `ProviderMessage` (the service's own `error.message`, `error`, `message` or `detail`). Its `Message` keeps the old status line and adds ` Provider message: …`, for example `Response status code does not indicate success: 404 (Not Found). Provider message: Specified model not found: wrong-model`. `LlmRateLimitException` now derives from it. Code that checks for the exact type `HttpRequestException` (`ex.GetType() == typeof(HttpRequestException)`, or xUnit's `Assert.ThrowsAsync<HttpRequestException>`) needs to accept the subtype; `catch (HttpRequestException)` is unaffected.
- **Every provider honours a configurable request timeout** instead of a fixed 120 s (Lekhak TR-RAG-010). `LlmCompletionOptions.RequestTimeout` sets it per call; `LlmConfig.RequestTimeout` sets the default for a provider from configuration or the builder. The host's own cancellation token is still respected. All seven built-in providers (Ollama, LM Studio, OpenAI-compatible, Azure AI Foundry, Google Gemini, Anthropic, ChatGPT subscription, and the local model) use the same timeout helper.
- **Token usage now carries the route, caller and reasoning split**. `TokenUsage` gains `ReasoningTokens`, `IsEstimated`, `Route` and `CallerTag`; `TokenUsageSummary` gains `TotalReasoningTokens` and `TotalCompletionTokens`. Every provider populates these fields on both non-streaming responses and the streamed `Completed` event. Venice reports `completion_tokens_details.reasoning_tokens`; other providers set `ReasoningTokens` to zero and mark usage as estimated only when the service sends none.

### New

- **Reasoning controls for Venice and OpenAI-style providers** (Lekhak TR-RAG-009). `LlmCompletionOptions` adds `DisableReasoning`, `MaxReasoningTokens` and `ReasoningEffort`. For Venice these map to `venice_parameters.disable_thinking`, `strip_thinking_response` and `max_thinking_tokens`; for OpenAI-style services they map to `reasoning_effort` and `max_reasoning_tokens`. The existing `venice_parameters.include_venice_system_prompt: false` is preserved when reasoning controls are set.
- **Session token/cost budget enforcement** (Lekhak TR-RAG-008 / TR-RAG-009). `BudgetEnforcingLlmProvider` wraps any `ILlmProvider` and refuses further calls once the session budget is exceeded, raising `TechieRagBudgetExceededException` before the underlying provider is asked. The exception carries the current usage, the budget and the caller tag. Use it for hard enforcement; for soft alerting, subscribe to `ITokenTracker.OnBudgetAlert` instead.
- **Codex agent file** (TechieFlow TR-RAG-003). The NuGet package now deploys `.codex/agents/techierag.toml` on build, so Codex consumers discover a native `techierag` specialist without scaffolding TechieFlow first.
- **Stale local model folders are replaced honestly** (Sevak TR-RAG-051). A file on disk that is larger or smaller than the pinned size is no longer treated as 95 % complete; it is reported as pending at its full pinned size and overwritten during the next download, so `GetTermsAsync` shows the real cost and verification no longer deletes stale files one by one.
- **The built-in local model can call tools** (Sevak TR-RAG-052). `LocalModel.Qwen25Instruct05B` and `LocalModel.Phi3Mini4kInstruct` report `SupportsToolCalling == true`. `LocalLlmProvider` prompts with the model's own tool format (Hermes-style `<tools>` / `<tool_call>` for Qwen2.5, JSON-mode for Phi-3), parses the output into `LlmResponse.ToolCalls`, and formats tool results back into the conversation, so `AgentLoopRunner` runs tools on the in-process model with no network.

The call examples are in the AI reference the package installs (`.techierag/TechieRag-AI-Reference.md`, sections "Why a call failed: `LlmHttpException`", "Consumption monitoring and budgets", "Reasoning controls", "Codex agent" and "Local model tool calling").

## Next release after 1.1.2

### Breaking changes

- **`WithPersistence(StoreProvider provider, string defaultUserId)` is removed** (Sevak TR-RAG-049). In 1.1.2 it captured every existing two-argument call `WithPersistence(provider, "Data Source=…")`, so the connection string became a user id and the tables moved to the per-user TechieRag folder. Now one method takes an optional connection string: `WithPersistence(StoreProvider provider, string? connectionString = null, string defaultUserId = "default")`.
  - A two-argument call means a connection string again, as in 1.0.8.
  - To name a user with the per-app default database, name the argument: `WithPersistence(StoreProvider.Sqlite, defaultUserId: "alice")`.
  - Code compiled against 1.1.2 that called the removed method throws `MissingMethodException` until it is rebuilt. A 1.1.2-era source call `WithPersistence(StoreProvider.Sqlite, "alice")` now passes "alice" as a connection string.

### Behaviour, stated plainly

- **`RerankConfig.Enabled` is the default for searches, not the switch that builds a reranker** (since REQ-RAG-047; Sevak TR-RAG-012). It decides whether a search reranks when the call passes no `SearchOptions.Rerank` and no workspace decides. A reranker is built whenever `Rerank.Source` is usable, even with `Enabled = false`. To build no reranker, which avoids the embedded model's download and any API key check, leave `Rerank.Source = None`. The XML documentation on `Enabled` now says this.
- **An unset `VectorStore.ConnectionString` reads the absolute per-app path** (from 1.1.2, REQ-RAG-122). `VectorStoreConfig.IsConnectionStringSet` is now public, so a host can tell "unset" from a value.
- **Disposing a local model while it answers no longer crashes the app** (REQ-RAG-129, Sevak TR-RAG-053). `LocalLlmProvider.Dispose` cancels the calls inside; each ends with `ObjectDisposedException`, and the native model is freed after the last has left. The new `DisposeAsync` completes once the memory is freed. `EstimateTokenCount` after a dispose now throws `ObjectDisposedException` instead of using the freed tokenizer.
- **The Anthropic provider keeps its endpoint's path** (REQ-RAG-133). It now posts to `{endpoint}/v1/messages`, or to `{endpoint}/messages` when the endpoint already ends in `/v1`. Before this, `https://api.z.ai/api/anthropic` went to `https://api.z.ai/v1/messages`. Endpoints with no path, such as Anthropic's own, behave as before.
- **`ListModelsAsync` now lists Anthropic models** through `GET /v1/models` with `x-api-key`, where it used to throw `NotSupportedException` (REQ-RAG-130).
- **A local model that cannot fit is refused before its download** (REQ-RAG-125). `LocalLlmProvider.LoadAsync` throws `LocalModelMemoryException` before the terms are asked and before the first byte, then checks again after the download.

### New

- Two generic routes reach any service without a release. `openai-compatible/<model>` uses the chat/completions format and `anthropic-compatible/<model>` uses the Anthropic Messages format, for example GLM at `https://api.z.ai/api/anthropic`. The endpoint comes from the app's Base URL (`CreateForModel(…, endpoint:)`, the new `UseLlmForModel(route, key, endpoint)`) or from an `@https://…` suffix on the route, which works on any route and wins. Both need an API key. Without an endpoint or a key, the call is refused before any request; the endpoint message names both ways to give one (REQ-RAG-130).
- `venice/<model>` reaches Venice AI at `https://api.venice.ai/api/v1` with Venice's own system prompt switched off (`venice_parameters.include_venice_system_prompt: false`). Tool calls and streaming work. For Venice's other switches, add a suffix to the model id (REQ-RAG-131).
- `LlmConnectorCatalog.Describe()` gives a settings page one row per connector: display name, whether it needs a key, an endpoint or a sign-in, local or hosted, the default endpoint and an example route (REQ-RAG-132).
- `ModelChooser` lets a small model choose which of several models does a piece of work. `ChooseAsync(request, candidates)` returns one candidate's id, a reason to show and log, and whether the small model chose or the fallback was used. A failure of the small model throws (Chatur TR-RAG-006).
- `LlmProviderFactory.ListModelsAsync(route or connector, apiKey, endpoint?)` lists the models an LM Studio, Ollama or OpenAI-compatible service reports (Lekhak TR-RAG-004).
- `LlmProviderFactory.CreateForModel(…, endpoint: url)` creates a provider for another host without rebuilding the route (Lekhak TR-RAG-005).
- `LocalLlmProvider.IsRuntimeAvailable`, `LocalModel.EstimateRequiredMemoryBytes(contextSize?)`, `AvailableMemory.Read()` and `LocalLlmOptions.DownloadProgress` tell a host before any download whether the local model will run and fit (Sevak TR-RAG-047).
- A release test fails on any public overload pair that gives one call two meanings, which is the defect class behind TR-RAG-049.

The call examples are in the AI reference the package installs (`.techierag/TechieRag-AI-Reference.md`, section "Phase-3 Additions").
