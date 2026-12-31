# TechieRag — Usage Guide

| | |
|---|---|
| App | TechieRag |
| Kind | library |
| Size | Large |
| Date | 2026-10-01 |

## Test users

The library has no users of its own. Live tests read their switches and credentials from the git-ignored `tests/verify/testsettings.Local.json` (laid over the committed `tests/verify/testsettings.json`), under the `Live` section, never from environment variables (24 Dec 2026). Example: `{ "Live": { "TechieRagLiveNetworkTests": "1" } }`.

| # | User | Password source | Role | Exists |
|---|---|---|---|---|
| 1 | none (library; no sign-in) | — | Developer running the test project | n/a |
| 2 | `Live:TechieRagLiveNetworkTests` = 1 | test setting, enables the live web tests | Maintainer | set per machine |
| 3 | `tests/TechieRag.Tests/livetests.settings.json` | git-ignored settings file holding `Postgres:ConnectionString`; written by `tests/TechieRag.Tests/livetests/start-postgres.sh`, which starts PostgreSQL 18 + pgvector in Docker with its own password; enables the `LivePostgres` tests (REQ-RAG-152). Also holds `ImageGeneration:*Key` and `Anthropic:ApiKey` (the `LiveImages` and `LiveAnthropic` tests, REQ-RAG-155, REQ-RAG-158). Never an environment variable | Maintainer | yes (Anthropic key added 2026-11-12) |
| 4 | staged weights under `~/.cache/techierag-models/bge-reranker-v2-m3` and `bge-m3` | files on disk; enable the live reranker and embedder tests | Maintainer | ask owner |
| 5 | `Live:TechieRagLiveLocalModel` (optional model id) and a local model downloaded under the model root | test setting plus files on disk; enable the live `TechieRag.Local` tests once a runtime is chosen for the platform | Maintainer | set per machine |
| 6 | `Live:TechieRagOpenCodeGoKey` | test setting (Local file only) holding an OpenCode Go key; enables `LiveOpenCodeGoTests` (test-only: apps pass keys in code) | Maintainer | set per machine |
| 7 | `Live:TechieRagTestGmailUser` + `Live:TechieRagTestGmailAppPassword` | test settings (Local file only): a DEDICATED Gmail test account (at least three INBOX messages) and its app password; enable `LiveGmailMailActionsTests`, which moves, labels and trashes real messages and puts them back | Maintainer | ask owner |

## Execution guide

Prerequisites: .NET 10 SDK (`bash .tfcore/utils/tf-build.sh` finds it on any host); Ollama with `bge-m3` pulled for the Ollama examples; the MAUI workloads only for `samples/TechieRag.Probe`.

```
dotnet restore TechieRag.slnx
dotnet build TechieRag.slnx --configuration Release
dotnet test tests/TechieRag.Tests/TechieRag.Tests.csproj --configuration Release
bash .tfcore/utils/tf-build.sh test tests/TechieRag.Tests/TechieRag.Tests.csproj
dotnet pack src/TechieRag/TechieRag.csproj -o ./local-feed -p:Version=1.0.8-local.1
```

There is no URL to open: the library is exercised through its tests, `samples/TechieRag.Probe` (Platform notes) and the consuming apps Sevak and MyDiary.

## How to test, screen by screen

### Ingestion
- **Sign in as:** user 1 (no sign-in)
- **Steps:** 1) Build a `TechieRagBuilder().UseOllama("http://localhost:11434", "bge-m3").UseSqliteVec("t.db")` instance and call `InitializeAsync()` 2) call `IngestTextAsync` twice with two short texts 3) call `IngestAsync` with a PDF and `IngestDirectoryAsync("./docs", "*.md")` 4) call `ListDocumentsAsync` and `GetStatsAsync`
- **Expected:** four or more documents listed with chunk counts above zero; a PDF yields page-numbered chunks; the statistics match the list.
- **Covers:** REQ-RAG-001

### Embedding providers and vector stores
- **Sign in as:** user 1
- **Steps:** 1) start the live server (`bash tests/TechieRag.Tests/livetests/start-postgres.sh`) and switch the builder to `UsePostgres(conn)` with the connection string from `livetests.settings.json`, then to `UseQdrant()` against a local Qdrant 2) repeat the ingestion steps 3) run `dotnet test --filter VectorStores`
- **Expected:** each store creates its tables or collections on initialise; upsert, filtered search, delete and stats behave identically; the hermetic store tests pass and the live PostgreSQL tests run when the variable is set.
- **Covers:** REQ-RAG-002, REQ-RAG-003, REQ-RAG-044

### Semantic search
- **Sign in as:** user 1
- **Steps:** 1) call `SearchAsync("What is TechieRag?", topK: 2)` after the ingestion steps 2) call it again with a `documentFilter` naming one document 3) pass `new SearchOptions { Rerank = true }` with a reranker configured
- **Expected:** two results in descending score between 0 and 1 with chunk text and metadata; the filtered call returns only that document's chunks; the reranked call reorders the candidates.
- **Covers:** REQ-RAG-004, REQ-RAG-097, REQ-RAG-098

### Configuration and DI
- **Sign in as:** user 1
- **Steps:** 1) a keyless `TechieRag` section in `appsettings.json` 2) `services.AddTechieRag(section, rag => rag.WithApiKeys(vectorStore: key))`, resolve `ITechieRag` 3) change the store type, resolve again 4) add a `VectorStore:ApiKey`, register again
- **Expected:** configured providers and the code key are used; step 3 uses the new store; step 4 is refused, naming the setting, not its value.
- **Covers:** REQ-FN-001, REQ-FN-066

### Embedded package
- **Sign in as:** user 1
- **Steps:** 1) reference `TechieRag.Embedded` and build with `.UseEmbedded().UseSqliteVec()` 2) subscribe to `ModelDownloadService.Instance.DownloadSizeKnown` and `ProgressChanged` 3) call `InitializeAsync()` once online, then again with the network off 4) call `EmbedAsync("hello")` 5) on Android or iOS, call `.UseEmbedded(EmbeddedModel.BgeM3)`
- **Expected:** `DownloadSizeKnown` fires first with the total ("2.3 GB" desktop, "91 MB" phone) before any byte; `Decline = true` there stops it with `ModelDownloadDeclinedException`; progress events follow; files land in `<LocalApplicationData>/TechieRag/models/<model>` unless `UseModelRoot(path)` or `TECHIERAG_MODEL_ROOT` moved them; the second initialise makes no network call; a 1024-dimension vector on a desktop, 384 (all-MiniLM-L6-v2) on Android and iOS; step 5 throws `NotSupportedException` naming 2.3 GB.
- **Covers:** REQ-RAG-005, REQ-RAG-053, REQ-RAG-054, REQ-RAG-055

### Local model (TechieRag.Local): terms and download
- **Sign in as:** user 1
- **Steps:** 1) reference `TechieRag.Local`; build with `.UseEmbedded().UseSqliteVec("app.db").UseLocalLlm()` 2) call `AskAsync("What does TechieRag do?")` without accepting terms 3) rebuild with `.UseLocalLlm(o => o.ConfirmTermsAsync = (terms, ct) => ShowTermsDialogAsync(terms))` and subscribe to `ModelDownloadService.Instance.DownloadSizeKnown` 4) ask again, stop the app mid-download, restart, ask again 5) after `LocalLlm.Register()`, call `LlmProviderFactory.CreateForModel("local/qwen2.5-0.5b-instruct", null)`
- **Expected:** 2) no network request; `LocalModelTermsNotAcceptedException.Terms` carries the licence and `TermsUrl`; 3)–4) the dialog gets the terms and size before the first byte, the download resumes from its `.part` file, each file is SHA-256 checked into `<ModelRoot>/<model>-<format>`; 5) a `LocalLlmProvider` with no endpoint or key.
- **Covers:** REQ-RAG-057, REQ-RAG-061, REQ-RAG-062, REQ-RAG-064, REQ-RAG-066

### Local model (TechieRag.Local): generation and limits
- **Sign in as:** user 1, with the model downloaded
- **Steps:** 1) iterate `GetLlmProvider()!.ChatStreamEventsAsync(...)`, then `CompleteAsync<MyDto>(...)` 2) send a prompt longer than the context 3) on a device with little free memory, call `LoadAsync()`
- **Expected:** 1) text deltas, then one `Completed` with usage from the model's own tokenizer; the DTO parses; 2) `LocalPromptTooLongException` naming both lengths, nothing generated; 3) `LocalModelMemoryException` naming the shortfall, the app keeps running. The engine is ONNX Runtime GenAI on every platform (`DECISIONS.md` 2026-09-25); the conformance suite runs these against the real engine with both models when a model is present, and against a scripted runtime otherwise.
- **Covers:** REQ-RAG-058, REQ-RAG-059, REQ-RAG-060, REQ-RAG-063, REQ-RAG-065

### LLM providers, RAG generation and structured output
- **Sign in as:** user 1, with one provider key in the environment
- **Steps:** 1) add `.UseOpenAICompatibleLlm(endpoint, key, "gpt-4o")` or `.UseOllamaLlm()` 2) call `AskAsync("What does TechieRag do?")` 3) iterate `AskStreamAsync` and `AskStreamWithSourcesAsync` 4) call `CompleteAsync<MyDto>("Return JSON with fields a and b")` 5) call `UseLlmForModel("claude-sonnet-4-5")` and check the resolved provider name
- **Expected:** an answer with sources and usage; text arrives in pieces, sources arrive as events; the DTO is populated; the router picks Anthropic from the model name alone.
- **Covers:** REQ-RAG-006, REQ-RAG-007, REQ-RAG-008, REQ-RAG-099, REQ-RAG-103

### OpenAI-compatible headers and OpenCode Go
- **Sign in as:** user 6
- **Steps:** 1) `.UseConnectorLlm(LlmConnectorCatalog.OpenCodeGoName, key, "kimi-k2.7-code")` 2) `ChatAsync` twice with one `LlmCompletionOptions.SessionId` 3) `UseOpenAICompatibleLlm(endpoint, key, model, new Dictionary<string, string> { ["x-tag"] = "1" }, "x-session")`
- **Expected:** 1)–2) answers, not 400 `MissingSessionID`; both requests carry the same `x-opencode-session`; 3) every request carries `x-tag` and `x-session`.
- **Covers:** REQ-RAG-109

### Ollama: context window and cut-off answers
- **Sign in as:** user 1, with Ollama serving `llama3.2`
- **Steps:** 1) `LlmProviderFactory.Create(ModelRouter.Require("ollama/llama3.2"), null, contextTokens: 32768)`; ask about the first sentence of a 6,000-word prompt 2) repeat without `contextTokens` 3) `MaxTokens = 20` on "Write a long story", chat and stream
- **Expected:** 1) quoted; 2) not, Ollama kept its small window; 3) `FinishReason` `length` on the reply and on `Completed`.
- **Covers:** REQ-RAG-112, REQ-RAG-113

### Agent loop, MCP tools and flows
- **Sign in as:** user 1, with a provider that supports tool calling
- **Steps:** 1) register a `get_weather` delegate on `ToolRegistry` and run `AgentLoopRunner` on "What is the weather in Pune?" 2) register an MCP server over stdio and repeat with one of its tools 3) run a five-node flow from the orchestration tests with a `MaxSteps` of 3
- **Expected:** the tool executes and the final answer uses its result; the MCP tool appears and executes through `McpToolHandler`; the flow stops at three steps with a coded `FlowMessage`.
- **Covers:** REQ-RAG-009, REQ-RAG-042, REQ-RAG-050, REQ-RAG-051, REQ-RAG-084, REQ-RAG-086, REQ-RAG-087

### Typed streaming and the streaming agent loop
- **Sign in as:** user 1, with LM Studio (or any of the six providers) serving a tool-capable model
- **Steps:** 1) with one `get_weather` tool in `LlmCompletionOptions.Tools`, iterate `provider.ChatStreamEventsAsync([ChatMessage.User("Weather in Pune?")], options)` 2) iterate `provider.ChatStreamAsync(...)` on the same prompt 3) register `get_weather` on a `ToolRegistry` and iterate `new AgentLoopRunner(provider, registry).RunStreamAsync(messages)`
- **Expected:** 1) `TextDelta` events (if the model writes any), then one `ToolCall` with name `get_weather` and complete JSON arguments, then one `Completed` with usage, last; 2) text only, as before; 3) text streams as it arrives, `ToolCallRequested` then `ToolExecuted` carrying the registry's result, the answer's text, then `Completed` with usage summed over the run.
- **Covers:** REQ-RAG-067, REQ-RAG-068

### Thinking text from reasoning models (phase 3)
- **Sign in as:** user 1, with a reasoning model on any built-in provider (for example `ollama/qwen3`, DeepSeek or Kimi on OpenAI-compatible, Claude on Anthropic)
- **Steps:** 1) iterate `ChatStreamEventsAsync` with `MaxReasoningTokens = 2048` 2) `ChatAsync` with the same options 3) with one tool, run `AgentLoopRunner.RunStreamAsync` on Anthropic with thinking on 4) repeat step 1 without the reasoning options on Anthropic
- **Expected:** 1) `Thinking` events, then `TextDelta` events with no `<think>` text in them, then one `Completed` 2) `LlmResponse.Thinking` holds the reasoning, `Content` the answer only 3) the tool turn succeeds; the service does not refuse it 4) no `Thinking` event.
- **Covers:** REQ-RAG-137, REQ-RAG-138, REQ-RAG-139, REQ-RAG-140, REQ-RAG-141, REQ-RAG-142, REQ-RAG-143, REQ-RAG-144

### Subscription catalog
- **Sign in as:** user 1
- **Steps:** 1) list `LlmConnectorCatalog.All.Where(c => c.Source == LlmSource.Subscription)` and read each row's `Subscription.Terms`, `AppliesTo` and `CheckedOn` 2) call `LlmProviderFactory.CreateSubscription(ModelRouter.Require("claude-subscription/claude-sonnet-4-5"), callback)`
- **Expected:** 1) six rows (ChatGPT, Claude, Gemini, Grok, Groq, Meta), each with its terms and the date 2026-09-24; only `chatgpt-subscription` (`LlmConnectorCatalog.ChatGptSubscriptionName`) is permitted and names `UseChatGptSubscriptionLlm`; Anthropic's reads "Not permitted"; 2) `SubscriptionSignInException` with code `SubscriptionNotPermitted` carrying Anthropic's terms. The research behind each row is in `DECISIONS.md`.
- **Covers:** REQ-RAG-070, REQ-FN-062

### Subscription sign-in (ChatGPT)
- **Sign in as:** user 1, with a ChatGPT account whose device-code sign-in is on (Settings → Security)
- **Steps:** 1) build with `.UseChatGptSubscriptionLlm((prompt, ct) => { OpenBrowser(prompt.VerificationUri); ShowCode(prompt.UserCode); return Task.CompletedTask; })`; the host opens the browser, never the library 2) call `AskAsync("What does TechieRag do?")`, enter the code and approve 3) restart with `new ChatGptSubscriptionOptions { SessionStore = mySecureStore }` and ask again 4) clear the store, use a callback that throws, ask again
- **Expected:** 1)–2) the callback receives `https://auth.openai.com/codex/device` and a one-time code; once approved the answer arrives; 3) nothing is asked; 4) `SubscriptionSignInException` with code `SubscriptionSignInRequired`. Choose a model with `ChatGptSubscriptionOptions.Model` or route `chatgpt-subscription/<model>`.
- **Covers:** REQ-RAG-069

### Agents package (Microsoft Agent Framework)
- **Sign in as:** user 1, with LM Studio running a tool-capable model (for example `qwen3-8b`) at `http://localhost:1234`
- **Steps:** 1) ingest a document with a known fact 2) build `new TechieRagAgentBuilder(rag).UseLmStudio("http://localhost:1234", "qwen3-8b").Build()` and `AskAsync` about that fact 3) repeat with `.UseConfiguredLlm()`, `.WithToolHandler(registry)` and `.WithTrace(progress)` 4) iterate `AskStreamAsync` 5) register `RegisterKnowledgeBase(new TechieRagRetrievalSource(rag), null, new RetrievalTurnState())` on a `ToolRegistry` for `AgentLoopRunner` and ask again
- **Expected:** 2) `[S1]`-style refs, `Sources` holds the passage, `Searches` shows a `strong` search; 3) the same via the configured provider; the registry tool runs and the trace shows `ToolCallRequested`, `ToolExecuted`, `FinalAnswer`; 4) `Sources` after the search, then tokens, then `Completed`; 5) the same JSON (refs, scores, `status`) the MAF agent saw.
- **Covers:** REQ-RAG-015, REQ-RAG-016, REQ-RAG-017

### Workspaces, memory and token tracking
- **Sign in as:** user 1
- **Steps:** 1) add `.WithPersistence(StoreProvider.Sqlite, "Data Source=ws.db").WithConversationMemory().WithUsageTracking(u => u.MaxCostUsd = 0.10m)` 2) create two workspaces with different documents through `WorkspaceManager` 3) chat twice in a thread, restart, reload the thread 4) read `GetTokenTracker().GetBudgetStatus()`
- **Expected:** retrieval in one workspace never returns the other's chunks; the thread reloads with both turns; usage and cost are recorded and the alert fires when the budget nears its ceiling.
- **Covers:** REQ-RAG-010, REQ-RAG-011, REQ-RAG-089, REQ-RAG-092

### Resilience and fallback
- **Sign in as:** user 1
- **Steps:** 1) point the primary provider at an endpoint that returns 429 with `Retry-After: 2` 2) configure `.WithFallbackLlm(f => f.Source = LlmSource.Ollama)` 3) call `AskAsync` 4) run `dotnet test --filter RetryHandler`
- **Expected:** the call waits the stated delay, retries, then fails over to the fallback and answers; the retry tests pass including the `Retry-After` parsing cases.
- **Covers:** REQ-RAG-012, REQ-RAG-013, REQ-NFR-002

### Data connectors and web ingestion
- **Sign in as:** user 2 (`Live:TechieRagLiveNetworkTests` = 1) for the live cases
- **Steps:** 1) run `ConnectorRunner` with a `RepositoryConnector` against a public GitHub repository, branch `main`, glob `*.md` 2) run an `EmailConnector` against an `.mbox` file 3) ingest one URL and crawl one site with depth 1 4) attempt a fetch to `http://127.0.0.1/` through the guarded handler
- **Expected:** per-item results and sync state for the repository run; messages ingested from the mbox with replies trimmed; the page and the crawled pages become documents; the loopback fetch is refused by the SSRF guard. A run stopped by a limit carries a code (see "Connector stop codes" under How to call it).
- **Covers:** REQ-RAG-074 to REQ-RAG-083

### Mail actions (move, Gmail label, Trash, dry run)
- **Sign in as:** user 1 for the scripted tests; user 7 for the live Gmail case
- **Steps:** 1) `ImapMailActions.Create(imapOptions).DryRunAsync([MailAction.Move(m1, "[Gmail]/All Mail"), MailAction.AddLabel(m2, "TechieRagLiveTest"), MailAction.Trash(m3)])` 2) list INBOX 3) `ApplyAsync` the same three actions 4) list INBOX again
- **Expected:** 1) three plans, each `Done` with its commands; Trash resolves to `[Gmail]/Trash`; 2) INBOX unchanged; 3) three `Done` results, one per message; 4) m1 and m3 gone from INBOX, m2 still there with the label. On a non-Gmail server a label returns `MailActionLabelsNotSupported`; a server without MOVE or UIDPLUS returns `MailActionMoveNotSupported`; nothing is ever permanently deleted.
- **Covers:** REQ-RAG-110, REQ-RAG-111

### Packaging and publishing
- **Sign in as:** user 1 (maintainer)
- **Steps:** 1) `dotnet pack` the three packages with `-p:Version=1.0.8-local.1` into `./local-feed` 2) `unzip -l` each `.nupkg` 3) dispatch `publish-nuget.yml` with `dry_run` true against `main`
- **Expected:** `TechieRag`, `TechieRag.Embedded`, `TechieRag.Telemetry`, `TechieRag.Local` and `TechieRag.Agents` pack with README, `buildTransitive` targets and symbols; the dry run derives a version and stops before pushing.
- **Covers:** REQ-FN-003, REQ-FN-004, REQ-FN-005, REQ-FN-065, REQ-FN-067

### Release version check (phase 2, 2026-10-06)
- **Sign in as:** user 1 (maintainer)
- **Steps:** 1) build, build the test project, `dotnet test --no-build` and pack all five projects with `-p:Version=1.1.2` into `./nupkgs` 2) `dotnet run .github/workflows/scripts/check-package-assembly-versions.cs -- ./nupkgs 1.1.2`
- **Expected:** `PASS 8 assemblies in 5 packages all carry 1.1.2.0`; any 1.0.0.0 assembly prints an `::error::` line and exits 1.
- **Covers:** REQ-FN-071

### Workspace pinning and testing (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) pin five documents in a workspace and ask a question 2) turn the workspace's rerank off while `Rerank.Enabled` is true, ask again 3) register a test double of `IWorkspaceManager` in DI before `AddTechieRag` and resolve a service that uses it
- **Expected:** 1) one filtered vector search covers the five 2) pinned results come back unreranked 3) the stand-in is used; no library client is built.
- **Covers:** REQ-RAG-114, REQ-RAG-115, REQ-RAG-116

### Connector run results and re-ingest (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) cancel a 10-item `ConnectorRunner` run after 3 items 2) start the next run with `ex.PartialResult.Sync` 3) skip an item for size on a `de-DE` thread 4) `IngestTextAsync(text, name, sourceKey: "k1", metadata)` twice with different text 5) re-sync a connector whose item changed
- **Expected:** 1) `ConnectorRunCanceledException` carries the sync state for the 3 items 2) those 3 are not fetched again 3) `Outcome` is `Skipped` and the size has no separator 4) `ListDocumentsAsync` shows one document with the second text 5) the item's document is replaced, not duplicated.
- **Covers:** REQ-RAG-117, REQ-RAG-118, REQ-RAG-120

### Mail parse notes, tool registry, flows (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) parse a message nested past `MimeParser.MaxNestingDepth` 2) `ToolRegistry.Register` the same name twice and list the tools 3) `FlowNodeCatalog.CreateNode(kind, id, "Zusammenfassen")` 4) ask a flow with one model step `UsesLanguageModel()` and `GetLanguageModelSteps()`
- **Expected:** 1) `ParsedMailMessage.Notes` names the skipped part 2) the name appears once, with the second definition 3) the node's `Name` is the given name 4) `true`, and the one step.
- **Covers:** REQ-RAG-119, REQ-RAG-121, REQ-RAG-123, REQ-RAG-124

### Storage defaults (phase 3)
- **Sign in as:** user 1, in an empty folder
- **Steps:** 1) build with `.UseSqliteVec()` and no path 2) read `DataRoot.DefaultDatabasePath` 3) put a `techierag.db` in the running folder and build again 4) `DataRoot.Set("<folder>")` and build again 5) call `.WithPersistence(StoreProvider.Sqlite, "Data Source=<folder>/app.db")` and read `GetConfig().Persistence` 6) read `new TechieRagConfig().VectorStore.IsConnectionStringSet`
- **Expected:** 1–2) the database is under `<LocalApplicationData>/TechieRag/data/<app name>/` 3) the running folder's file is used and a warning names it 4) the database is under the given folder 5) the connection string is the one passed and the user is `default` (Sevak TR-RAG-049) 6) false.
- **Covers:** REQ-RAG-122

### Local model fit check before the download (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) read `LocalLlmProvider.IsRuntimeAvailable`, `LocalModel.Phi3Mini4kInstruct.EstimateRequiredMemoryBytes()` and `AvailableMemory.Read()` with the network off 2) load a model while free memory is below its estimate 3) set `LocalLlmOptions.DownloadProgress` and load a model that is not yet downloaded
- **Expected:** 1) all three answer with no request sent 2) `LocalModelMemoryException` before the terms are asked and before any byte is requested 3) every report names this model and the last is `Completed`.
- **Covers:** REQ-RAG-125

### Local model unload while answering (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) load a local model and start three `ChatAsync` calls at once 2) while the first answers, `await provider.DisposeAsync()` 3) call `ChatAsync` again
- **Expected:** 1–2) all three calls end with `ObjectDisposedException`, `DisposeAsync` completes within a second, the app keeps running 3) `ObjectDisposedException` at once.
- **Covers:** REQ-RAG-129

### Model routing: listing, endpoint and model choice (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) `LlmProviderFactory.ListModelsAsync(LlmConnectorCatalog.Require("lmstudio"), null, "<LM Studio URL>")` 2) `CreateForModel("lmstudio/<id>", null, endpoint: "<LM Studio URL>")` and chat 3) `new ModelChooser(<small model>).ChooseAsync("hi", [fast, deep])` with a "fast" and a "deep" `ModelCandidate` 4) the same with "Review this C# class for thread-safety bugs." 5) stop the small model's server and choose again
- **Expected:** 1) the ids LM Studio serves 2) the reply comes from that host 3) the fast model, `Source = SmallModel`, a reason 4) the deep model 5) the exception is thrown, no choice is returned.
- **Covers:** REQ-RAG-126, REQ-RAG-127, REQ-RAG-128

### Any service by route, Venice and the connector list (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) `CreateForModel("anthropic-compatible/glm-4.6", "<Z.ai key>", endpoint: "https://api.z.ai/api/anthropic")` and chat 2) `CreateForModel("openai-compatible/glm-4.6", "<key>")` with no endpoint 3) `CreateForModel("venice/zai-org-glm-5-1", "<Venice key>")` and chat with your own system prompt 4) `LlmConnectorCatalog.Describe()`
- **Expected:** 1) GLM answers 2) `InvalidOperationException` naming the Base URL and the `@https://` suffix 3) Venice answers in your system prompt's voice, with no Venice persona 4) rows for venice, openrouter, openai-compatible and anthropic-compatible, each with an example route.
- **Covers:** REQ-RAG-130, REQ-RAG-131, REQ-RAG-132, REQ-RAG-133

### Provider error text (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) `CreateForModel("venice/wrong-model", "<Venice key>")` and `ChatAsync` 2) the same with a wrong key and a real model 3) `CreateForModel("ollama/no-such-model", null)` and stream a chat
- **Expected:** 1) `LlmHttpException`, `StatusCode` 404, `ProviderMessage` naming the unknown model 2) `StatusCode` 401, `ProviderMessage` about the key 3) `LlmHttpException` before the first token, `ProviderMessage` "model 'no-such-model' not found".
- **Covers:** REQ-RAG-134

### PostgreSQL end to end (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) `bash tests/TechieRag.Tests/livetests/start-postgres.sh` 2) build with `.UsePostgres(<connection string from livetests.settings.json>)` and a 1024-dimension embedder, `InitializeAsync()` 3) `IngestTextAsync` one text and `SearchAsync` for it 4) create a thread, add two messages, read them back 5) create a workspace, read it back 6) start four `PgVectorStore`s at once on a new schema
- **Expected:** 3) the text comes back 4) both messages, in order 5) the same name and settings 6) all four start, no `23505` error.
- **Covers:** REQ-RAG-152

### Host data skill and Undo (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) register a `HostEntity("task", …)` with `title` (required), `due` and `priority` fields and all five handlers on a `HostDataSkill` 2) run `new AgentLoopRunner(llm, skill)` on "add task call the bank at 3" after `skill.BeginTurn("t1")` 3) read `skill.TurnChanges` 4) `UndoAsync` that change 5) ask to change a task's title, then `UndoAsync` 6) ask to create a task with a `colour` field
- **Expected:** 2) the create handler runs with the title and time 3) one `Created` change, `TurnId` "t1" 4) the task is gone 5) the old title is back 6) a failed tool result naming `colour`; the handler never runs.
- **Covers:** REQ-RAG-153, REQ-RAG-154

### Sevak fixes for 1.1.10
- **Sign in as:** user 1
- **Steps:** 1) with `Anthropic:ApiKey` in `livetests.settings.json`, `dotnet test tests/TechieRag.Tests --filter "Category=LiveAnthropic"` 2) `AgentLoopRunner` with a `rag-search` tool on Phi-3 mini, a question that needs a search 3) 15 entities on a `HostDataSkill`, one agent call on Qwen 2.5 0.5B 4) `skill.BeginTurn("t2", ["task"])`, then ask to list people
- **Expected:** 1) `claude-sonnet-5-5` answers with `Temperature = 0.3f` set 2) a `rag-search` step, then a real answer 3) an answer, no `LocalPromptTooLongException` 4) the tools name only `task`; the call for `person` is refused with `HostDataEntityNotOffered`.
- **Covers:** REQ-RAG-158, REQ-RAG-159, REQ-RAG-160

### Sevak and AstroLyfe fixes of 13 November for 1.1.10
- **Sign in as:** user 1
- **Steps:** 1) `start-postgres.sh`, then the `LivePostgres` tests 2) `.UsePgVector(cs).WithPersistence(StoreProvider.Postgres, cs)` on a new database, ingest two texts, `SearchAsync(question, 2)` five times 3) `InitializeAsync` on an older database with an IVFFlat index 4) `WithPersistence(StoreProvider.Sqlite, ...)`, one call, then a second client reads `GetUsageByDay` and `GetUsageByMonth` 5) `new EmbeddedEmbeddingProvider(folder)` with bge-m3 in your folder, embed, then `IsModelDownloaded()` and `GetModelDirectory()`
- **Expected:** 1) all pass 2) two results each time 3) a replacement warning; `IdxChunksEmbedding` is `hnsw` 4) the call is in both totals 5) `true`, and your folder.
- **Covers:** REQ-RAG-161, REQ-RAG-162, REQ-RAG-163

### Claude prices for 1.1.10
- **Sign in as:** user 1
- **Steps:** 1) `new TokenUsageTracker()`, record 1,000,000 input and 100,000 output tokens on `claude-sonnet-5-5` 2) record 1,000 tokens on a model the table does not know, for example `claude-opus-6`, with `OnPriceNotKnown` subscribed 3) read `GetSessionUsage()` 4) `SetModelPricing("claude-opus-6", 4m, 20m)` and record it again
- **Expected:** 1) `EstimatedCostUsd` 3.00 2) `IsPriceKnown` false, cost 0, the event fires 3) `UnpricedOperationCount` 1, `IsCostComplete` false, the cost total holds only step 1 4) priced, `IsPriceKnown` true.
- **Covers:** REQ-RAG-164

### Image generation (phase 3)
- **Sign in as:** user 1
- **Steps:** 1) `ImageGenerationProviderFactory.CreateForModel("venice/venice-sd35", "<Venice key>").GenerateImageAsync("a lighthouse", ImageSize.Square1024)` 2) the same with `openai/gpt-image-1` and `gemini/gemini-2.5-flash-image` 3) `openai/gpt-image-1` with size 800x600 4) `openai-compatible/<model>@https://<service>/v1` 5) `azure-openai/<deployment>` with your resource endpoint 6) `openai-compatible/<model>` with no endpoint
- **Expected:** 1) and 2) a 1024x1024 PNG and the usage 3) `ArgumentException` naming the allowed sizes, no request 4) and 5) a PNG from that service 6) `InvalidOperationException` asking for an endpoint.
- **Covers:** REQ-RAG-155, REQ-RAG-156, REQ-RAG-157

### Built-in model JSON call without guidance (28 November fixes)
- **Sign in as:** user 1
- **Steps:** 1) on a Mac, `Phi3Mini4kInstruct`, `ChatAsync` with `JsonSchema` 2) the same again 3) the same on Windows
- **Expected:** 1) an answer that parses as the schema's object, no `OnnxRuntimeGenAIException` 2) the same, without a guidance attempt 3) an answer, guided by the schema.
- **Covers:** REQ-RAG-174

### Tool call cut off at the output limit (28 November fixes)
- **Sign in as:** user 1
- **Steps:** 1) Anthropic, `Tools = [write_file]`, `MaxTokens = 200`, stream a request for a long file in one call 2) the same with `MaxTokens = 32000`
- **Expected:** 1) no `ToolCall` event; `Completed` has `OutputLimitReached` true and `IncompleteToolCall.Name` `write_file` 2) one `ToolCall` event with whole JSON arguments, `OutputLimitReached` false.
- **Covers:** REQ-RAG-176

### Mail HTML and the UID after a move (28 November fixes)
- **Sign in as:** user 1
- **Steps:** 1) `MimeParser.Parse` a newsletter with a `text/html` part 2) `ImapMailActions.MoveAsync` one message to `Money` on a UIDPLUS server 3) `MoveAsync` the result's `new MailMessageRef(TargetFolder, NewUid, NewUidValidity)` back to `INBOX`
- **Expected:** 1) `Html` holds the anchors and their `href`s; `Body` is the readable text 2) `NewUid` and `NewUidValidity` are set 3) the message is back in the inbox, no search.
- **Covers:** REQ-RAG-178

### JSON schema, call price, Mac memory, sign-in stand-in, untrimmed Catalyst Release (26 December, next release)
- **Sign in as:** user 1
- **Steps:** 1) LM Studio, `CompleteAsync<City>` 2) a model with no price, `ChatAsync` 3) on a Mac, load phi-3 mini with little memory free 4) host test, `UseLoopbackStandIn = true`, both addresses a `127.0.0.1` stand-in 5) Probe, Catalyst Release, `-p:MtouchLink=None`
- **Expected:** 1) a filled `City` via `json_schema` 2) `Usage.IsPriceKnown` false, not $0 3) refused, short by the gap to `vm_stat`'s free figure 4) the stand-in's code and answer; other hosts refused 5) links, no `_RegisterCustomOps`.
- **Covers:** REQ-RAG-008, REQ-RAG-164, REQ-RAG-060, REQ-RAG-069, REQ-FN-055

### Terminal sessions from chat (TechieRag.Terminals)
- **Sign in as:** user 1; host app on feed `nupkg/terminals`, `1.3.0-terminals.20261229h`
- **Steps:** 1) open `codex` 2) it asks 3) the agent answers 4) the owner types 5) close
- **Expected:** 1) exact path, arguments, folder approved 2) the question's lines shown 3) exact text approved, sent 4) agent input dropped 5) only its processes end.
- **Covers:** REQ-FN-073 to REQ-FN-081, REQ-NFR-008, REQ-NFR-009

```csharp
var host = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = approvalScreen, Policy = policy });
var tools = new TerminalToolHandler(host, new TerminalScope(account, workspace)); // IToolHandler for the agent
host.OutputReceived += (_, e) => window.Write(e.Value.Data);                      // raw bytes: window only
host.PossibleInputRequest += (_, e) => chat.ShowWaiting(e.Value);
window.KeyTyped += text => session.TypeFromOwner(text);
```

## Automated tests

```
bash .tfcore/utils/tf-build.sh test tests/TechieRag.Tests/TechieRag.Tests.csproj
dotnet test tests/TechieRag.Tests --filter "Category=LiveNetwork"   # Live:TechieRagLiveNetworkTests = 1
bash tests/TechieRag.Tests/livetests/start-postgres.sh && dotnet test tests/TechieRag.Tests --filter "Category=LivePostgres"   # writes livetests.settings.json; stop-postgres.sh removes both
bash .tfcore/utils/tf-build.sh test tests/TechieRag.Agents.Tests/TechieRag.Agents.Tests.csproj
dotnet test tests/TechieRag.Agents.Tests --filter "Category=LiveLmStudio"   # Live:TechieRagLiveLmStudioModel = qwen3-8b; optional Live:TechieRagLiveLmStudioEndpoint
bash .tfcore/utils/tf-build.sh test tests/TechieRag.Local.Tests/TechieRag.Local.Tests.csproj
dotnet test tests/TechieRag.Local.Tests --filter LiveLocalLlmTests   # optional Live:TechieRagLiveLocalModel = qwen2.5-0.5b-instruct
dotnet test tests/TechieRag.Local.Tests --filter LiveHuggingFaceTests   # Live:TechieRagLiveHuggingFace = 1; downloads about 900 MB
dotnet test tests/TechieRag.Tests --filter "Category=LiveOpenCodeGo"   # Live:TechieRagOpenCodeGoKey in the Local file
dotnet test tests/TechieRag.Media.Tests --filter "DisplayName~REQ-RAG-180|DisplayName~REQ-RAG-183"   # Live:TechieRagLiveClipRun = 1; real talking clips, about 6 minutes, only with over 50% memory free
dotnet test tests/TechieRag.Tests --filter "Category=LiveImages"   # keys in livetests.settings.json, ImageGeneration section; billed
```
Local-model live tests skip until a model is downloaded and never download; agents' LM Studio tests skip unless `Live:TechieRagLiveLmStudioModel` is set.
1,776 xUnit tests in four projects (1,457 core, 222 local model, 64 media, 33 agents); live tests skip with a reason. Run 2026-12-29, each project alone: 1,689 passed, 87 skipped, 0 failed. Local-model tests need about 4.6 GB free for phi-3-mini, else the memory gate skips them.

## Known limitations

- SQLite search is an exact managed scan by design (no sqlite-vec, no approximate index): 0.24 s at 50,000 chunks of 1024 dimensions on a desktop (Platform notes). Past a few hundred thousand chunks, use pgvector or Qdrant.
- ONNX Runtime's and ONNX Runtime GenAI's NuGet packages link nothing on Mac Catalyst; TechieRag's own build targets add the link (ORT-001, ORTGENAI-001, `docs/TechieRag-OnnxRuntime-Feedback.md`, `docs/TechieRag-OnnxRuntimeGenAI-Feedback.md`).
- GenAI's Android library `libmat.so` is not 16 KB page aligned; a store release for Android 15+ waits on GenAI's fix (ORTGENAI-002).
- Web page and site-crawl ingestion are the web routes; transcript ingestion was removed by owner decision on 2026-09-24 (REQ-RAG-076 N/A, code deleted under BRD-164).
- The email connector has only run against mbox files, not a live IMAP server (REQ-RAG-081).
- IMAP connects to the server you name, LAN or loopback included: the SSRF guard covers fetched URLs, which can come from content, not a configured mail server (REQ-RAG-082).
- On the iPhone a model download can stop with "The network connection was lost", most likely when the phone auto-locks; press again unlocked and it resumes.
- `TechieRag.Local` has no engine on an Intel Mac (GenAI ships none): `PlatformNotSupportedException`. Subscription sign-in: REQ-RAG-069 and REQ-RAG-070.
- `TechieRag.Agents`: citation refs live in memory against the `AgentSession` object, so a serialized and restored session restarts at S1; a traced agent (`WithTrace`) runs one turn at a time; MAF approval requests (`PendingApprovals`) are surfaced, not resumed for you.
- Keys are refused in an appsettings section (any `ApiKey` or `Headers`); pass them in code with `AddTechieRag(section, rag => rag.WithApiKeys(...))` (REQ-FN-066). An app that kept keys there fails at startup after upgrading.
- The `opencode-go` connector reaches OpenCode Go's `chat/completions` models only; its `/responses` and `/messages` models are not reached (REQ-RAG-109).
- Ollama's request mapping sends no `tool_calls` on assistant messages and Gemini's sends tool results as a `tool` role, not `functionResponse`; multi-turn tool use there relies on the server tolerating that (unchanged by REQ-RAG-067).
- `LlmConfig.MaxContextTokens` is `int?`, unset by default (was `int`, 128000); code that reads it into an `int` stops compiling after upgrading (REQ-RAG-113).
- An app that names no SQLite folder and has no `techierag.db` in its running folder starts with an empty database under `<LocalApplicationData>/TechieRag/data/<app name>/` after upgrading; give a full path to keep the old location (REQ-RAG-122).
- Registering a tool name twice keeps the last definition; it used to list both (REQ-RAG-121).
- From 1.1.10 the host-data tools other than the first no longer list the entities' fields; they point to the first tool (REQ-RAG-160).
- From 1.1.10 `PgVectorStore` uses an HNSW index. On a database an older version made, the first start replaces the IVFFlat index with HNSW, slow on a large table (REQ-RAG-161). A pgvector older than 0.8.0 answers a filtered search, or one for more than 1,000 results, by an exact scan; older than 0.5.0, or a vector wider than 2,000 dimensions, has no vector index and every search is exact.
- From 1.1.10 `WithPersistence` also writes every token usage to a `TrTokenUsage` table in the same database; `UsageTracking.PersistUsage = false` turns it off. Usage from before 1.1.10 was never kept, so ranges start at the upgrade. A custom `ITokenTracker` throws `NotSupportedException` from the new range methods (REQ-RAG-162).
- From 1.1.10 a model with no price in the token tracker's table is "price not known" (`TokenUsage.IsPriceKnown` false, counted in `UnpricedOperationCount`), not $0, and a price key no longer prices another version (`claude-opus-5` does not price `claude-opus-5-7`). Claude prices were read on 2026-11-13; a model Anthropic adds later needs `SetModelPricing` or a newer package. Cache reads and writes are not priced (REQ-RAG-164).
- From 1.1.10 `EmbeddedEmbeddingProvider.GetModelDirectory()` names the folder the model runs from (the folder a provider loaded it from, or an older version's complete copy), not always `<ModelRoot>/<model>`; the download folder is `EmbeddedModel.GetModelDirectory()` (REQ-RAG-163).
- Image generation is reached only through `ImageGenerationProviderFactory`, not the builder or `ITechieRag`; one image per call, no editing. Gemini returns an exact size only for 1024x1024 (REQ-RAG-155). OpenAI and Gemini have not been called live yet (keys).
- The `azure-openai` image route has only run against a stand-in, not a real Azure resource (REQ-RAG-157).
- The Mac guidance fallback is proven with a stand-in, not on a Mac (REQ-RAG-174).
- `MailActionResult.NewUid` is null on a server without UIDPLUS (REQ-RAG-178).
- The graphics-card picture model (Phi-4 multimodal) is refused, not loaded: no GPU runtime is chosen (REQ-RAG-146, ORTGENAI-003).
- Next release: an unpriced call, free local models included, reads `IsPriceKnown` false (REQ-RAG-164); `JsonMode` without `JsonSchema` still fails on LM Studio (REQ-RAG-008); the Mac memory figure counts inactive pages (REQ-RAG-060); the untrimmed Release link fix has no iOS run yet (REQ-FN-055).
- Connector documents are keyed `connector:<type>:<source name>:<item id>`; documents ingested by an older package have no key, so the first re-sync after upgrading adds one copy per item before replacing works (REQ-RAG-120).

## Platform notes

### Platform support matrix (REQ-FN-054, BRD-88)

Each cell reads **supported** (built for it, no recorded run there yet), **tested** (the probe app ran there: device and date), or **not supported**. The same table is in the phase-1 BRD §9; change both together, and only from a recorded probe run (the runbook below, step "Record").

| Package | Windows | macOS / Mac Catalyst | Android | iOS |
|---|---|---|---|---|
| `TechieRag` | tested (Windows 11 laptop, Mi NoteBook Pro, probe Windows head, 2026-09-24) | tested (owner's Mac, Apple M4 Max, probe Mac Catalyst head, 2026-09-25) | tested (Galaxy S23, probe, 2026-09-25) | tested (iPhone 17 Pro, probe, 2026-10-04) |
| `TechieRag.Embedded` | tested (Windows 11 laptop, Mi NoteBook Pro, probe Windows head, bge-m3, 2026-09-24) | tested (owner's Mac, Apple M4 Max, probe Mac Catalyst head, bge-m3, 2026-09-25) | tested (Galaxy S23, probe, all-MiniLM-L6-v2, 2026-09-25) | tested (iPhone 17 Pro, probe, all-MiniLM-L6-v2, 2026-10-04) |
| `TechieRag.Agents` | supported ² | supported ² | supported ² | supported ² |
| `TechieRag.Local` | tested (Windows 11 laptop, Mi NoteBook Pro, probe Windows head, Phi-3 mini, 2026-09-25) ³ | tested (owner's Mac, Apple M4 Max 36 GB, macOS 27, probe Mac Catalyst head, Phi-3 mini, 2026-09-25) | tested (Galaxy S23, probe, Qwen2.5 0.5B, 2026-09-25) ³ | tested (iPhone 17 Pro, probe, Qwen2.5 0.5B, 2026-10-04) ³ |

2. Shipped 2026-09-24 (REQ-RAG-016); plain .NET, no native code; the probe does not exercise it.
3. ONNX Runtime GenAI 0.16.0 on all four platforms (`DECISIONS.md` 2026-09-25; Mac Catalyst wiring REQ-FN-058). Windows, the Galaxy S23 and the owner's iPhone generated through the probe. Numbers: "Local model: measured per platform".

### Local model: measured per platform (REQ-FN-060, BRD-108)

One recorded run per row (device, date); change a row only from another (runbook step "Record").

| Platform | Device | Date | Model | How measured | First token (s) | Tokens per second | Peak memory |
|---|---|---|---|---|---|---|---|
| Windows 11 | Mi NoteBook Pro (Core i5-11300H, 16 GB) | 2026-09-24 | Qwen2.5 0.5B (earlier third-party ONNX copy, not TechieRag's conversion) | GenAI 0.16.0 directly, plain process | 0.2–0.4 | 45–52 | 555 MB |
| Windows 11 | Mi NoteBook Pro (Core i5-11300H, 16 GB) | 2026-09-24 | Phi-3 mini 4k (desktop default) | GenAI 0.16.0 directly, plain process | not recorded | 7.5 | 3.0–3.3 GB |
| macOS | owner's Apple M4 Max (36 GB, macOS 27) | 2026-09-25 | Qwen2.5 0.5B (TechieRag's conversion) | GenAI 0.16.0 directly, plain process | 0.03 | 329–359 | 610 MB |
| macOS | owner's Apple M4 Max (36 GB, macOS 27) | 2026-09-25 | Phi-3 mini 4k | GenAI 0.16.0 directly, plain process | 0.12 | 61–69 | 2.7 GB |
| Mac Catalyst | owner's Apple M4 Max (36 GB, macOS 27) | 2026-09-25 | Phi-3 mini 4k (Catalyst default) | probe, second button, Debug, through `TechieRag.Local`; two runs | 0.11–0.52 | 65–73 | 1.96–2.17 GB |
| iOS (simulator) | iPhone 17 Pro simulator (iOS 26.1) on the owner's Mac | 2026-09-25 | Qwen2.5 0.5B (phone default, TechieRag's conversion) | probe, second button, Debug, through `TechieRag.Local` | 0.10 | 301 | 460 MB |
| Windows 11 | Mi NoteBook Pro (Core i5-11300H, 16 GB) | 2026-09-25 | Phi-3 mini 4k (desktop default) | probe, second button, Debug, through `TechieRag.Local`; after the 2.7 GB download and a fresh launch | 0.26–0.32 | 7.4–12.9 | 3.41–3.44 GB |
| Android (emulator) | emulator `pixel_5_-_api_32` (Android 12, x86_64, 2 GB) on the Windows 11 laptop | 2026-09-25 | Qwen2.5 0.5B | probe, second button, Debug; after the download and a fresh launch | 0.41 | 22.5–43.2 | 737–775 MB |
| Android | owner's Samsung Galaxy S23 (SM-S911B, Snapdragon 8 Gen 2, 8 GB, Android 16) | 2026-09-25 | Qwen2.5 0.5B (phone default) | probe, second button, Debug; after the 333 MB download and two fresh launches | 0.06–0.10 | 112–114 | 703–763 MB |
| iOS | owner's iPhone 17 Pro (iOS 27.0.1) | 2026-10-04 | Qwen2.5 0.5B (phone default) | probe, second button, Debug; two fresh launches | 0.07–0.08 | 155 | 485 MB |

Peak memory: Windows, peak working set; macOS, peak resident set; Mac Catalyst and iOS, peak physical footprint. First token includes reading the prompt. Evidence: `tests/.artifacts/probe/` and `tests/.artifacts/local-llm-bench/`.

### Local model: engine comparison on the Windows laptop (2026-09-24)

Both engines on the Windows 11 laptop (Core i5-11300H, 16 GB; WSL gets 7.6 GB) before the owner chose one (`DECISIONS.md` 2026-09-25). Same prompt, greedy, 128 tokens, three runs per row. Raw JSON: `tests/.artifacts/local-llm-bench/`.

| Platform | Model | Engine | Load (s) | First token (s) | Tokens per second | Peak memory |
|---|---|---|---|---|---|---|
| Windows 11 | Qwen2.5 0.5B (0.9 GB ONNX int4 / 0.5 GB GGUF q4_k_m) | ONNX Runtime GenAI 0.16.0 | 2.7–3.3 | 0.16–0.50 | 37–52 | 555 MB |
| Windows 11 | Qwen2.5 0.5B | LLamaSharp 0.27.0 | 1.0–1.5 | 0.43–0.79 | 23–31 | 509 MB |
| Windows 11 | Phi-3 mini 4k (2.7 GB ONNX int4 / 2.4 GB GGUF q4) | ONNX Runtime GenAI 0.16.0 | 12.5–24.7 | 1.0–2.1 (one cold 11.0) | 5.7–7.5 | 3.0–3.3 GB |
| Windows 11 | Phi-3 mini 4k | LLamaSharp 0.27.0 | 3.3–4.3 | 1.5–1.8 | 5.8–6.0 | 3.6 GB |
| WSL2 Ubuntu (same laptop) | Qwen2.5 0.5B | ONNX Runtime GenAI 0.16.0 | 1.1–1.5 | 0.09–0.18 | 74–86 (contended runs 25–35) | 582 MB |
| WSL2 Ubuntu | Qwen2.5 0.5B | LLamaSharp 0.27.0 | 0.4–0.6 | 0.12–0.23 | 58–64 (contended runs 10–34) | 612 MB |
| WSL2 Ubuntu | Phi-3 mini 4k | ONNX Runtime GenAI 0.16.0 | 5.3–6.1 | 0.52–1.44 | 6.1–8.4 | 3.1–3.3 GB |
| WSL2 Ubuntu | Phi-3 mini 4k | LLamaSharp 0.27.0 | 2.2–2.7 | 0.67–2.0 | 4.6–6.7 | 3.7 GB |

Both engines count three fixed sentences identically (Qwen2.5 10 / 13 / 12, Phi-3 12 / 14 / 13).

### What the packages do per platform

- **Model root (REQ-RAG-053).** Every model downloads to `<LocalApplicationData>/TechieRag/models/<model>`: `%LOCALAPPDATA%\TechieRag\models` on Windows; `~/Library/Application Support/TechieRag/models` on macOS and Mac Catalyst (inside the container when sandboxed); the app's private `files` folder on Android; `<app container>/Library/Application Support/TechieRag/models` on iOS. .NET reports `Documents` as `LocalApplicationData` on iOS and Mac Catalyst, so TechieRag uses `<home>/Library/Application Support` there: models never land in the user's Documents. Move it with `builder.UseModelRoot(path)`, `ModelRoot.Set(path)` or `TECHIERAG_MODEL_ROOT` before the first load.
- **Phone default (REQ-RAG-054).** `UseEmbedded()` picks bge-m3 (1024 dimensions, 2.3 GB) on Windows, macOS and Mac Catalyst, and all-MiniLM-L6-v2 (384 dimensions, 91 MB, English) on Android and iOS. `UseEmbedded(EmbeddedModel.BgeM3)` on a phone throws `NotSupportedException` naming 2.3 GB. Vectors from the two are not comparable; the embedding signature flags a mixed corpus.
- **Download size and progress (REQ-RAG-055).** `ModelDownloadService.Instance.DownloadSizeKnown` fires once per download with the bytes still to fetch, before the first byte; set `e.Decline = true` to stop (for example off Wi-Fi) and the call throws `ModelDownloadDeclinedException`. `ProgressChanged` then reports `BytesDownloaded` of `TotalBytes`. Interrupted downloads resume from `<file>.part`. The reranker uses the same service.
- **Local model (REQ-RAG-057 to REQ-RAG-066).** `UseLocalLlm()` picks Qwen2.5 0.5B Instruct (Apache-2.0) on Android and iOS with a 2,048-token context, and Phi-3 mini 4k Instruct (MIT) elsewhere with 4,096; `UseLocalLlm("phi-3-mini-4k-instruct")` on a phone throws `NotSupportedException`. Nothing downloads before the host accepts the terms (`LocalLlmOptions.TermsAccepted`, or `ConfirmTermsAsync` with licence, URL and size); the files come once from Hugging Face (Qwen: `techierathore/Qwen2.5-0.5B-Instruct-onnx-genai`; each pinned to a commit) through `ModelDownloadService` (size first, resumable, `TECHIERAG_MODEL_BASE_URL` as `<mirror>/<model>-<format>/<file>`) into `<ModelRoot>/<model>-<format>`, SHA-256 checked; then it works offline. Free memory below weights + context + 256 MB throws `LocalModelMemoryException` before loading.
- **Any Hugging Face model (REQ-RAG-108).** `UseLocalLlm(LocalModel.FromHuggingFace("Arm/gemma-3-1b-instruct-onnx-genai-int4-emb-int8"))` runs any public ONNX Runtime GenAI model by name (optional `folder` and `version`). The model card's licence, terms URL and size reach `ConfirmTermsAsync` (or `GetTermsAsync()`) before any file; only the engine's files download, each checked against Hugging Face's fingerprint (SHA-256, or the git SHA-1 of a small file). An unpinned name is pinned once, so later starts are offline. Gated or private models are refused (no token); `TECHIERAG_MODEL_BASE_URL` does not apply. The model's own chat template and `genai_config.json` limits are used.
- **GGUF models (REQ-RAG-058, REQ-RAG-192…195).** `LocalModel.FromHuggingFace(repository, "x.gguf", "<commit>")` runs on llama.cpp in the package, same calls and download; `.WithAdapter(...)` adds a LoRA. macOS and Mac Catalyst so far; proof `samples/TechieRag.GgufProof`.
- **Native ONNX Runtime (REQ-FN-055).** `TechieRag.Embedded` ships `buildTransitive/TechieRag.Embedded.targets`: on Mac Catalyst it links ONNX Runtime's static xcframework (its own package links nothing); on untrimmed iOS and Mac Catalyst builds (`MtouchLink=None` in any configuration, or Debug with no link mode set) it compiles a `RegisterCustomOps` stub; on Android it checks ONNX Runtime's `.aar` (arm64-v8a, x86_64) arrived. A consuming app writes no native wiring. Properties: `TechieRagOnnxRuntimeVersion` (when the app pins another ONNX Runtime), `TechieRagDisableOnnxNativeWiring`, `TechieRagDisableOnnxCustomOpsStub`.
- **Native ONNX Runtime GenAI (REQ-FN-058).** `TechieRag.Local` ships `buildTransitive/TechieRag.Local.targets`: on Mac Catalyst it links the `ios-arm64_x86_64-maccatalyst` slice of GenAI's xcframework (GenAI's own package links nothing there); on Android it checks GenAI's `.aar` (arm64-v8a, x86_64) arrived. A consuming app writes no native wiring. Properties: `TechieRagOnnxRuntimeGenAIVersion` (when the app pins another GenAI), `TechieRagDisableLocalNativeWiring`.
- **SQLite search (REQ-RAG-056).** `SqliteVecStore` search is an exact managed cosine scan on every platform (SIMD scoring, a bounded top-K heap), the supported path. sqlite-vec is not used: phones and the Catalyst sandbox cannot load native extensions. Measured 2026-09-24 with `SqliteSearchBenchmarkTests`, WSL on the Windows 11 laptop, top-10, median of 5; the old path is the pre-2026-09-24 implementation:

| Chunks | Dimensions | Old path (ms) | New path (ms) | Speed-up | Top-10 ranking |
|---:|---:|---:|---:|---:|---|
| 1,000 | 1024 | 72.2 | 16.3 | 4.4x | identical |
| 10,000 | 1024 | 625.4 | 69.7 | 9.0x | identical |
| 50,000 | 1024 | 1896.4 | 238.2 | 8.0x | identical |
| 1,000 | 384 | 12.1 | 3.7 | 3.3x | identical |
| 10,000 | 384 | 177.8 | 27.1 | 6.6x | identical |
| 50,000 | 384 | 690.4 | 108.6 | 6.4x | identical |

Raw output: `tests/.artifacts/benchmarks/sqlite-search.md` and `.json`. Re-run: set `Live:TechieRagSearchBenchmark` to 1 in `tests/verify/testsettings.Local.json`, then `dotnet test tests/TechieRag.Tests --filter SqliteSearchBenchmarkTests`.

### The probe app (REQ-FN-056)

`samples/TechieRag.Probe` is a .NET MAUI app (Windows, Mac Catalyst, Android, iOS). **Embed, store, search** (`RunEmbedButton`) embeds three sentences, stores them in SQLite, searches "What is the capital of France?" and shows the top result (`TopResultLabel`), load, embed, store and search timings (`TimingsLabel`) and a result line (`ResultLineLabel`, also logged as `TECHIERAG_PROBE_RESULT:` and in `probe-result.txt`). Pass: `Done` and "Paris is the capital city of France."; the second press gives warm timings. **Generate one sentence** (`RunGenerateButton`, REQ-FN-059) runs the default local model through `TechieRag.Local` (terms dialog first) and shows a sentence (`GeneratedSentenceLabel`), load, first-token, tokens-per-second and peak-memory figures (`GenerationTimingsLabel`) and status (`GenerateStatusLabel`); result prefix `OK generate`. Numbers: "Local model: measured per platform".

**Launch settings (new in the next release).** `Probe:Launch` in `samples/TechieRag.Probe/appsettings.json`, never the environment; the build makes it from `appsettings.json.in` (all off) and embeds it, so edit, then rebuild. `AutoRun`: `off` (default), `embed` or `local` presses that button on start (a first local run still waits for **Accept**, pressed by automation). `LaunchFolder` (Windows, Mac Catalyst, iOS): a new, empty folder in this repository's own `tests/.artifacts`, reached through no link. `AllowModelDownload` (default `false`): otherwise a test launch stays offline, naming the missing files. `-p:ProbeProfile=ci` embeds the CI profile instead (CI's Android build only).

`AutoRun` on or a `LaunchFolder` makes a test launch: it writes only into its folder, refused before any write when its settings are missing, malformed or inconsistent. Android uses a fresh app-storage folder per launch and the extras `autorun` / `autorunlocal`; a download needs the bundled leave and `--ez allowdownload true` on that intent; every launch restarts from the settings. Only a manual launch uses normal app storage.

Recorded runs:

| Head | Device | Date | Model | Top result | Load / embed / store / search (ms) | Evidence |
|---|---|---|---|---|---|---|
| Windows | Windows 11 laptop (Mi NoteBook Pro) | 2026-09-24 | bge-m3 | Paris (0.796) | first press 149,242 (incl. 2.3 GB download) / 594 / 326 / 353; second run 21,271 / 1,361 / 330 / 345 | `tests/.artifacts/probe/windows-result*.txt`, `windows-probe*.png` |
| Android | emulator, Pixel 5 profile, Android 12 x86_64 | 2026-09-24 | all-MiniLM-L6-v2 | Paris (0.824) | first press 113,914 (incl. 91 MB download) / 1,268 / 2,753 / 4,040; second press 0 / 1,334 / 208 / 217 | `tests/.artifacts/probe/android-*` |
| Mac Catalyst | owner's Mac (Apple M4 Max) | 2026-09-25 | bge-m3 | Paris (0.796) | first press 107,208 (incl. 2.3 GB download) / 64 / 32 / 35; re-run 3,959 / 90 / 45 / 37 | `tests/.artifacts/probe/maccatalyst/` on the Mac |
| Android | owner's Galaxy S23 (Android 16) | 2026-09-25 | all-MiniLM-L6-v2 | Paris (0.824) | 8,243 / 53 / 122 / 222 | `tests/.artifacts/probe/android-phone-20260925/` |
| iOS | owner's iPhone 17 Pro | 2026-10-04 | all-MiniLM-L6-v2 | Paris (0.824) | first press 9,703 (incl. 91 MB download) / 13 / 21 / 16; second press 0 / 29 / 4 / 5 | `tests/.artifacts/probe/ios-device-20261004/` |

CI (`.github/workflows/probe.yml`, REQ-FN-057) builds all four heads on every push (Apple heads on macOS, iOS for the simulator), presses the button on Windows (UI Automation) and on an Android emulator (`autorun`; CI profile `-p:ProbeProfile=ci`, `tests/probe/probe.settings.ci.json`), and ends with a "Probe heads" table: each head built, failed or not run.

### Owner's runbook: build, deploy, run and record the probe (REQ-FN-069, BRD-165)

Run every command from the repository root. Each head needs the .NET 10 SDK and its MAUI workload (`dotnet workload install maui` installs all of them).

**Windows (any Windows 10 or 11 PC)**

1. Build: `dotnet build samples/TechieRag.Probe/TechieRag.Probe.csproj -f net10.0-windows10.0.19041.0`
2. Deploy: nothing to install; the app is `samples\TechieRag.Probe\bin\Debug\net10.0-windows10.0.19041.0\win-x64\TechieRag.Probe.exe`.
3. Run: start it and press **Embed, store, search**, or let the script press it and save the result: `powershell -ExecutionPolicy Bypass -File samples\TechieRag.Probe\scripts\Invoke-ProbeWindows.ps1 -Exe <the exe above> -OutDir tests\.artifacts\probe`. Wait for `Done` (the first press downloads 2.3 GB), then press once more for warm timings.
4. Record: step "Record" below.

**Mac (Mac Catalyst head)**

1. Once: install the Xcode that matches the .NET iOS workload (Xcode 26 for .NET 10), open it once to accept its licence, then `sudo dotnet workload install maui-maccatalyst`.
2. Build: `dotnet build samples/TechieRag.Probe/TechieRag.Probe.csproj -f net10.0-maccatalyst`. An untrimmed build (a Debug build, or `-p:MtouchLink=None`) compiles the ONNX custom-ops stub with `xcrun clang`. A link error naming `RegisterCustomOps` or `onnxruntime` means the native wiring failed: copy the error into the Remarks of REQ-FN-055 and stop.
3. Deploy and run: `dotnet build samples/TechieRag.Probe/TechieRag.Probe.csproj -f net10.0-maccatalyst -t:Run`; press **Embed, store, search** twice (first press: 2.3 GB). Unattended: set `AutoRun` and a new `LaunchFolder` (Launch settings above), rebuild and run, then set `AutoRun` back to `off`. Compile-only variants: `bash samples/TechieRag.Probe/scripts/build-matrix.sh tests/.artifacts/<new folder> catDbg android`.
4. Record: step "Record".

**Android phone**

1. Once: on the phone open Settings, About phone, tap Build number seven times; then in Developer options turn on USB debugging. Connect it by USB, accept the prompt, and check that `adb devices` lists it (`adb` is in the Android SDK's `platform-tools`).
2. Build: `dotnet build samples/TechieRag.Probe/TechieRag.Probe.csproj -f net10.0-android`
3. Deploy: `adb install -r samples/TechieRag.Probe/bin/Debug/net10.0-android/com.techierathore.techierag.probe-Signed.apk`
4. Run: open **TechieRag Probe**, press **Embed, store, search** (first press: 91 MB, use Wi-Fi), press again. Unattended: `bash samples/TechieRag.Probe/scripts/run-android-emulator.sh <the apk> tests/.artifacts/probe` (also on a connected phone; saves result and screenshot). Its permissions (`AllowDeviceCommands`, `AllowNetwork`, `AllowModelDownload`, `ModelHost`, `NetworkTimeoutSeconds`) are in `tests/probe/probe.settings.json` (or `--settings <file>`), made all off by `bash samples/TechieRag.Probe/scripts/probe-settings.sh init`. Exit 3: not allowed; 4: download without network; 5: bad settings.
5. Record: step "Record".

**iPhone**

1. Once, on the Mac: sign Xcode in to your Apple ID (Xcode, Settings, Accounts); `sudo dotnet workload install maui-ios`; connect the iPhone, trust the Mac, turn on Developer Mode (Settings, Privacy and Security). In Xcode, run any iOS app with bundle identifier `com.techierathore.techierag.probe` once on the phone to create the provisioning profile. Details: `docs/TechieRag-iPhone-Setup.md`.
2. Build: `dotnet build samples/TechieRag.Probe/TechieRag.Probe.csproj -f net10.0-ios -p:RuntimeIdentifier=ios-arm64`. When the Mac's Xcode is not the one .NET for iOS asks for, add `-p:ValidateXcodeVersion=false`; `bash samples/TechieRag.Probe/scripts/select-xcode.sh ios` says whether you need it.
3. Deploy and run: `dotnet build samples/TechieRag.Probe/TechieRag.Probe.csproj -f net10.0-ios -p:RuntimeIdentifier=ios-arm64 -t:Run -p:_DeviceName=<UDID from xcrun devicectl list devices>` (same flag as step 2). Signing needs step 1 done. On the phone trust the developer if asked (Settings, General, VPN and Device Management), open **TechieRag Probe**, press **Embed, store, search** (91 MB first time) twice.
4. Record: step "Record".

**Record (every device)**

1. Keep the `ResultLineLabel` text of both presses (a screenshot is enough) and note the device model and the date.
2. Add a row to "Recorded runs" above: head, device, date, model, top result, the four timings of both presses.
3. When the status is `Done` and the top result is the Paris sentence, change that platform's `TechieRag` and `TechieRag.Embedded` cells in the matrix above and in the phase-1 BRD §9 to `tested (<device>, <date>)`. If it failed, leave `supported` and write the error in the Remarks of REQ-FN-056.
4. Press **Generate one sentence** (`RunGenerateButton`, REQ-FN-059) the same way, accept the terms, record time to first token, tokens per second and peak memory from `GenerationTimingsLabel` in "Local model: measured per platform" (device, date, model), and set the `TechieRag.Local` cell to `tested (<device>, <date>)`. Phones download Qwen2.5 0.5B (333 MB, pinned commit of `techierathore/Qwen2.5-0.5B-Instruct-onnx-genai`); no mirror needed.
5. Or paste the result lines to an agent with "record this probe run"; it makes the same edits.

## How to call it

Install from nuget.org (no token, no `nuget.config` edit):

```
dotnet add package TechieRag
dotnet add package TechieRag.Embedded
dotnet add package TechieRag.Telemetry
dotnet add package TechieRag.Local       # in-process model, ONNX Runtime GenAI on all four platforms
dotnet add package TechieRag.Agents      # Microsoft Agent Framework over TechieRag
```

Register through the builder or DI:

```csharp
using TechieRag;
using TechieRag.Embedded;

var rag = new TechieRagBuilder()
    .UseEmbedded()                       // embeddings: the model downloads once, then works offline
    .UseSqliteVec("app.db")              // zero-config local vector store
    .UseOllamaLlm(model: "llama3.2")     // optional: any of six providers, or UseLlmForModel("gpt-4o")
    .WithConversationMemory()
    .WithUsageTracking(u => u.MaxCostUsd = 1.00m)
    .WithLogging(loggerFactory)
    .Build();

services.AddTechieRag(configuration.GetSection("TechieRag"), rag => rag.WithApiKeys(llm: llmKey));   // appsettings path; keys only in code
```

One call per public service:

| Service | Call |
|---|---|
| Ingestion | `await rag.InitializeAsync(); await rag.IngestAsync("file.pdf"); await rag.IngestDirectoryAsync("./docs", "*.md"); await rag.IngestTextAsync(text, "name", metadata);` |
| Search | `var hits = await rag.SearchAsync("query", topK: 5, documentFilter: null);` |
| RAG answer | `var r = await rag.AskAsync("question"); await foreach (var piece in rag.AskStreamAsync("question")) …` |
| Multi-turn RAG | `await rag.ChatWithRagAsync("message", history);` |
| Streaming with sources | `await foreach (var ev in rag.AskStreamWithSourcesAsync("question")) …` |
| Structured output | `var dto = await rag.GetLlmProvider()!.CompleteAsync<MyDto>("Return JSON …");` |
| Tools and agent loop | `new ToolRegistry().Register("get_weather", schema, args => …); await new AgentLoopRunner(provider, registry).RunAsync(prompt);` |
| Typed streaming | `await foreach (LlmStreamEvent e in provider.ChatStreamEventsAsync(messages, options)) { /* e.Kind: TextDelta → e.Text, ToolCall → e.ToolCall, Completed → e.Usage, e.FinishReason */ }` |
| Streaming agent loop | `await foreach (AgentStreamEvent e in new AgentLoopRunner(provider, registry).RunStreamAsync(messages, options, progress)) …` |
| Agentic retrieval (classic loop) | `new ToolRegistry().RegisterKnowledgeBase(new TechieRagRetrievalSource(rag), new RetrievalToolOptions { TopK = 5 }, state); options.SystemPrompt = AgenticInstructions.Default;` |
| Agents (Microsoft Agent Framework) | `dotnet add package TechieRag.Agents` then `var agent = new TechieRagAgentBuilder(rag).UseLmStudio("http://localhost:1234", "qwen3-8b").Build(); var r = await agent.AskAsync("question"); // r.Answer, r.Sources, r.Searches` |
| Agents over TechieRag's own LLM, tools and trace | `new TechieRagAgentBuilder(rag).UseConfiguredLlm().WithToolHandler(registry).WithTrace(progress).WithChatHistoryProvider(new ConversationMemoryChatHistoryProvider(memory)).Build();` or `services.AddTechieRagAgent(b => b.UseConfiguredLlm());` |
| Seam adapters | `IChatClient c = new LlmProviderChatClient(provider); IList<AITool> t = ToolHandlerFunctions.From(handler); IToolHandler h = AIToolHandler.FromAgent(agent.Agent); aiAgent.WithAgentSteps(progress);` |
| MCP tool servers | `var client = McpClient.Create(new McpServerConfig { Command = "npx", Arguments = […] }, policy); builder.WithToolHandler(await McpToolHandler.CreateAsync([client], policy));` |
| Flows | `var flow = FlowSerializer.FromJson(json); await new FlowRunner(runtime).RunAsync(flow, input);` |
| Workspaces and threads | `builder.WithPersistence(StoreProvider.Sqlite, "Data Source=ws.db"); var ws = rag.GetWorkspaceManager()!;` |
| Reranking | `builder.WithReranker(RerankSource.LocalOnnx); await rag.SearchAsync("q", new SearchOptions { Rerank = true });` |
| Connectors | `var result = await rag.IngestConnectorAsync(new RepositoryConnector(options), previousSync: null, runOptions);` |
| Mail actions | `var actions = ImapMailActions.Create(imapOptions); var plans = await actions.DryRunAsync([MailAction.Trash(MailMessageRef.FromConnectorItemId(item.Id))]); var results = await actions.ApplyAsync([...]);` switch on `MailActionCodes` |
| Web ingestion | `var fetcher = new HttpWebContentFetcher(); await rag.IngestUrlAsync("https://…", fetcher); await rag.IngestSiteAsync("https://…", fetcher, new WebCrawlOptions { MaxDepth = 1 });` |
| Token tracking | `var status = rag.GetTokenTracker().GetBudgetStatus();` |
| Telemetry | `services.AddTechieRagTelemetry(o => { o.EnableTracing = true; o.Endpoint = "http://localhost:4318"; });` |
| Local model | `builder.UseLocalLlm(o => o.ConfirmTermsAsync = (terms, ct) => AskUserAsync(terms.LicenceName, terms.TermsUrl));` or `UseLocalLlm("qwen2.5-0.5b-instruct")` or `UseLocalLlm(new DirectoryInfo(folder), LocalChatTemplate.ChatMl)`; `LocalLlm.Register()` for `LlmSource.Local` and `local/<model>` |

Connector stop codes (REQ-RAG-082): switch on these `ConnectorErrorCodes` constants, never on the English message. A budget that ends the run early comes back on `ConnectorRunResult.LimitCode` / `ConnectorIngestionResult.LimitCode` with `ReachedLimit = true` (sync state kept; the next run resumes); a limit that fails the run is thrown as `ConnectorException` with `ErrorCode` set.

| Constant | Value | Where it appears | Meaning |
|---|---|---|---|
| `RunByteBudgetReached` | `ConnectorRunByteBudgetReached` | `LimitCode` | fetched text reached `ConnectorRunOptions.MaxTotalBytes` |
| `RunItemLimitReached` | `ConnectorRunItemLimitReached` | `LimitCode` | `ConnectorRunOptions.MaxItems` items fetched |
| `RunPageLimitReached` | `ConnectorRunPageLimitReached` | `LimitCode` | `ConnectorRunOptions.MaxPages` pages listed |
| `ImapLiteralTooLarge` | `ConnectorImapLiteralTooLarge` | `ConnectorException.ErrorCode` | the IMAP server announced a literal beyond `ImapMailboxOptions.MaxMessageBytes`; dropped before allocating |
| `ImapResponseLineTooLong` | `ConnectorImapResponseLineTooLong` | `ConnectorException.ErrorCode` | the IMAP server sent an unterminated response line past the reader's line limit |

Exact signatures are in `docs/TechieRag-AI-Reference.md` (also installed into a consumer's repository as `.techierag/TechieRag-AI-Reference.md` on build); the maintainer's map of each service is `docs/TechieRag-DevGuide.md`.
