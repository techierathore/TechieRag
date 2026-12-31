# TechieRag feedback — found while building TrStudio

| | |
|---|---|
| App | TrStudio |
| Upstream | TechieRag |
| Updated | 2026-12-26 (TR-RAG-007 to TR-RAG-011 copied in from the reports the owner supplied: one fault of TR-RAG-007 fixed for the next TechieRag release; the rest is new capability, put to the owner as Decisions 5 to 9 on TechieRag's decision page); 2026-11-19 (copy created in the TechieRag repository from TrStudio's `docs/TrStudio-TechieRag-Feedback.md` of 2026-11-15; TR-RAG-002 to TR-RAG-006 answered under each entry: fixed for the next TechieRag release); 2026-12-24: the section "What TrStudio must call for pictures and talking video" added by TechieRag (BRD-235 to BRD-240); 2026-12-24 10:05: that section now takes `TechieRag.Media` as a package and lists the steps from 1.1.5 (BRD-241) |

## Summary

11 entries: 0 blocking. TR-RAG-007 to TR-RAG-011 (filed by 2026-12-26) are open: one fault in TR-RAG-007 (an unpriced call read as $0) was fixed upstream on 2026-12-26; its balance controls and TR-RAG-008 to TR-RAG-011 are new capability waiting on TechieRag's owner (Decisions 5 to 9). TR-RAG-001 fixed upstream in 1.1.7; TR-RAG-002 to TR-RAG-006 fixed upstream on 2026-11-19 for the next TechieRag release, not yet re-checked here. With that release TrStudio adds the `TechieRag.PgVector` package (TR-RAG-006).

Nothing is blocked. On 15 Nov 2026 TrStudio moved from 1.0.5 to TechieRag 1.1.5, the newest on nuget.org (the only source this Mac's settings list); 1.1.5 already carries TR-RAG-001's fix, `ChatMessage.UserWithImages`, though Prompt studio still posts pictures directly. TR-RAG-005 and TR-RAG-006 were checked again on 1.1.5: both are still there and are rewritten against it, each with the smallest program that shows it. TR-RAG-002 to TR-RAG-004 were not part of this check and keep their July text.

## What TrStudio must call for pictures and talking video (from TechieRag, 2026-12-24)

TechieRag now makes pictures and talking clips itself, in TrStudio's own process: no ComfyUI, no separate model program. TrStudio's side is a later job; this is what it will call. Package `TechieRag.Media` (new, `net10.0`, macOS on Apple Silicon), published with the other TechieRag packages at the same version from the next TechieRag tag (TechieRag REQ-FN-072). Take it by package reference, never by a project path; it needs `TechieRag` at the same version.

**TrStudio's project file.** Every TechieRag package carries the same version, so one property holds it; set it to the number of TechieRag's next tag (the tag without its `v`):

```xml
<PropertyGroup>
  <TechieRagVersion>(the number of TechieRag's next tag)</TechieRagVersion>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="TechieRag" Version="$(TechieRagVersion)" />
  <PackageReference Include="TechieRag.PgVector" Version="$(TechieRagVersion)" />
  <PackageReference Include="TechieRag.Media" Version="$(TechieRagVersion)" />
</ItemGroup>
```

Nothing else goes in the project file: the package carries its native files (`libtechierag_h3.dylib`, `h3_shaders.metal`, `libtechierag_sd.dylib`, under `runtimes/osx-arm64/native`), and its own build file copies them beside TrStudio's program. No cmake and no native build on TrStudio's side. Proven on a plain `net10.0` console program on this Mac (TechieRag `tests/.artifacts/media-package/Delivery/index.html`); a Mac Catalyst head was not tried, so if the media calls run there and say a library or `h3_shaders.metal` is missing, file it here as a new entry.

**Moving TrStudio from TechieRag 1.1.5 to that version** (from the answered entries TR-RAG-002 to TR-RAG-006 below), in order:

1. Change every TechieRag `PackageReference` to `$(TechieRagVersion)` as above; all TechieRag packages must carry the same number. Remove any `ProjectReference` to `TechieRag.Media.csproj`.
2. Add `TechieRag.PgVector` (TR-RAG-006): `UsePgVector` in `RagModule` now lives there. No code changes; without it `Build()` names the missing package.
3. Add `TechieRag.Media` for pictures and talking video (this section).
4. TR-RAG-003: in `CharacterBibleService`, drop the over-fetch and the in-memory owner and character filter; pass `new SearchOptions { TopK = n, MetadataFilter = new Dictionary<string, string> { ["userId"] = userId.ToString(), ["characterId"] = characterId.ToString() } }` to `SearchAsync`.
5. TR-RAG-004: where TrStudio falls back to keyword matching, narrow the broad `catch` around TechieRag calls to `catch (EmbeddingUnavailableException)` (namespace `TechieRag.Models`). Optional: the broad `catch` still works.
6. TR-RAG-002: no change; metadata stays `Dictionary<string, object>` and values still need `?.ToString()` before `Guid.TryParse`.
7. TR-RAG-005: no change; the bare file path TrStudio passes to `UseSqliteVec` still works.
8. Build and run TrStudio, check each of TR-RAG-002 to TR-RAG-006 again on the new version, and mark each one re-checked in this file.

**Make the generator once** (one per app is enough; generations in one process run one at a time):

```csharp
using TechieRag.Media;

var media = new MediaGenerator(new MediaGeneratorOptions
{
    HuggingFaceToken = userKeyOrNull,   // optional; sent only to huggingface.co, never stored
});
var progress = new Progress<MediaProgress>(p => ShowProgress(p.Stage, p.Completed, p.Total));
```

**A picture** (SD-Turbo, 5.2 GB downloaded once, about 10 seconds a picture, about 5.5 GB of memory):

```csharp
MediaResult picture = await media.GeneratePictureAsync(new PictureRequest
{
    Prompt = "Papa in a bright living room, 3D animated family film",
    OutputPath = Path.Combine(projectFolder, "pictures", "s1.png"),
    // Width = 512, Height = 512, Steps = 4, Seed = 42 by default
}, progress, cancellationToken);
// picture.FilePath is the PNG; picture.Elapsed the time taken
```

**A talking clip** (MiniMax H3; 144 GB downloaded once into the TechieRag model folder; 480 x 864 by default):

```csharp
MediaResult clip = await media.GenerateVideoAsync(new VideoRequest
{
    Prompt = sceneDirection,                       // scene, action, camera, and the line in quotes
    Pictures = [papaPicture, rivanPicture],        // Picture 1, Picture 2 in the direction
    Voices = [papaVoiceSample],                    // 2 to 15 s each, at most 3
    Seconds = 4.5,                                 // rounded up to 24 fps on H3's frame grid
    OutputPath = Path.Combine(projectFolder, "clips", "s1.mp4"),
}, progress, cancellationToken);
// clip.FilePath is the MP4 with sound
```

**What TrStudio should know.**

- **Progress.** `Stage` is `download` (counts in bytes) first, then the engine's stages (`text encoder`, `denoise`, `video VAE`, `FFmpeg` for video; `sampling`, `vae_decode` for pictures). `Total` is 0 when unknown.
- **Downloads.** To download before the first generation (a "get the model" button), call `media.EnsureModelAsync(MediaModel.MiniMaxH3Talking, progress)`. A stopped download resumes. Files land in `<TechieRag model root>/media/<model>`; `media.GetModelDirectory(model)` says where.
- **Cancelling.** The token cancels a download at once and a video at the engine's next step; a picture runs to its end (about 10 seconds).
- **Errors.** A bad request (no picture, a missing file, a size that is not a multiple of 32) throws `ArgumentException` before anything downloads; an engine failure throws `MediaGenerationException` with the engine's message; video on anything but Apple Silicon macOS throws `PlatformNotSupportedException`.
- **FFmpeg** must be installed (Homebrew's `/opt/homebrew/bin` is found without setup); the H3 engine writes the MP4 through it.
- **Memory.** `VideoRequest.LowMemory` is on by default (the transformer read from disk block by block). Do not run a large local text model at the same time on a 64 GB Mac.
- **Building.** Nothing to build: the package carries both native libraries, built on Apple Silicon by TechieRag's publishing workflow.

The proof (one picture, one talking clip of reel-06 scene 1, both through these calls) is in TechieRag's `tests/.artifacts/picture-and-video-models/Delivery/index.html`.

## Entries

### TR-RAG-001 — No way to send a picture to a language model through `ILlmProvider`

Fixed upstream: closed 2026-10-18, fixed in TechieRag 1.1.7 (`ChatMessage.UserWithImages(text, images)` with `ChatContentPart` / `ChatImage`; every built-in vision provider encodes the parts in its own wire format).

- **Severity:** major
- **Blocks:** no — text chat worked; the picture case posted directly to the model, and the work carried on
- **Repro:** configure a vision-capable OpenAI-compatible model and look for a way to attach image bytes: `ChatMessage.Content` is one `string`, `LlmCompletionOptions` has no image field, `ILlmProvider` has no image overload (checked by reflection over `TechieRag.dll` 1.0.5)
- **Expected:** a way to pass an image (bytes and media type, or a data or web address) with the text of a user turn, so vision models work through `ChatAsync`
- **Actual:** only text turns can be sent
- **Encountered in:** REQ-RAG-005 (Prompt studio, BRD-90)
- **Workaround:** for an OpenAI-compatible vision endpoint, `PromptChatService` posts a multimodal chat-completion directly over `HttpClient` (a `content` array with an `image_url` data address); Anthropic and Gemini rows degrade with a clear message; non-vision rows are refused up front
- **Suggested fix:** content parts (text plus image address or bytes) on `ChatMessage` and `ILlmProvider.ChatAsync`, mirroring the OpenAI and Anthropic multimodal message shape

### TR-RAG-002 — `IngestTextAsync` metadata type differs from the reference document — **fixed upstream 2026-11-19, ships in the next TechieRag release, not yet re-checked here**

- **Severity:** minor
- **Blocks:** no — the dictionary value type was changed to `object` and the work carried on
- **Repro:** call `IngestTextAsync(text, documentId, metadata, ct)` with a `Dictionary<string, string>` as `.techierag/TechieRag-AI-Reference.md` (written for v2.0) documents
- **Expected:** the shipped signature matches the reference: `Dictionary<string, string>?`
- **Actual:** 1.0.5 takes `Dictionary<string, object>?`; compile error, and `SearchResult.Chunk.Metadata` values come back as `object`, so callers must call `?.ToString()` before parsing (for example `Guid.TryParse`)
- **Encountered in:** REQ-RAG-004 character bible, `CharacterBibleService`
- **Workaround:** values typed as `object` and converted to text on read
- **Suggested fix:** align the reference document with the shipped signature, or standardise on `Dictionary<string, string>` for metadata

> **Reply from TechieRag, 2026-11-19 — fixed for the next release (`TechieRag#REQ-RAG-171`).** The reference was wrong, not the package; the reference now matches it. Its "Document Processing" block shows `Task<string> IngestTextAsync(string text, string documentName, Dictionary<string, object>? metadata = null, …)` and the keyed overload, says metadata values come back as `object` (a `JsonElement` once read from a store, so `?.ToString()` before `Guid.TryParse`, as you do), and gives `IngestAsync` and `IngestDirectoryAsync` their real return types (`Task<string>`, `Task<IReadOnlyList<string>>`; the block said `IngestionStats`). The signature stays `Dictionary<string, object>`: changing it would break every app built on it. **Proving test:** `REQ-RAG-171 ReferenceShowsTheShippedIngestTextSignature` checks every `IngestTextAsync` declaration in both copies of the reference against the shipped interface by reflection; it fails on 1.2.0's reference and passes now.

### TR-RAG-003 — `SearchAsync` cannot filter by metadata such as owner or character — **fixed upstream 2026-11-19, ships in the next TechieRag release, not yet re-checked here**

- **Severity:** minor
- **Blocks:** no — results are over-fetched and filtered in memory, and the work carried on
- **Repro:** call `SearchAsync(query, topK, documentFilter, ct)` and try to limit results to one `characterId` or `userId`
- **Expected:** a metadata equality filter, or a per-collection scope, applied inside the vector store
- **Actual:** only `documentFilter` (document id) exists
- **Encountered in:** REQ-RAG-004 character bible (owner and character scoping, BRD-81)
- **Workaround:** fetch more results and re-apply the owner and character filter against the stored rows
- **Suggested fix:** a metadata filter on `SearchAsync`, so a multi-user vector search is scoped on the server

> **Reply from TechieRag, 2026-11-19 — fixed for the next release (`TechieRag#REQ-RAG-169`).** `SearchOptions.MetadataFilter` keeps only chunks whose metadata carries every given text value: `new SearchOptions { TopK = 5, MetadataFilter = new Dictionary<string, string> { ["userId"] = userId.ToString() } }`. PgVector and the SQLite store apply it in their own query, so the result is the best matching chunks; other stores widen their candidates until they have enough. **Tests:** `REQ-RAG-169 SqliteFilterFindsTheSmallOwner` (a 10-result over-fetch misses the small owner, the filter finds both chunks), `PgVectorFiltersInsideTheQuery` (real PostgreSQL 18), `DefaultFilterWidensUntilItFindsTheSmallOwner`, `UnusableKeyIsRefused`. Not on 1.2.0. **Close:** drop the over-fetch in `CharacterBibleService`.

### TR-RAG-004 — An embedding-service outage surfaces as a raw network exception — **fixed upstream 2026-11-19, ships in the next TechieRag release, not yet re-checked here**

- **Severity:** minor
- **Blocks:** no — every TechieRag call is wrapped and falls back to keyword matching, and the work carried on
- **Repro:** stop the default Ollama embedding endpoint (`localhost:11434` refused) and call `InitializeAsync`, `SearchAsync` or `IngestTextAsync`
- **Expected:** a typed signal that embeddings are unavailable
- **Actual:** the raw `HttpRequestException` / `SocketException` from `OllamaEmbeddingProvider.EmbedAsync` reaches the caller
- **Encountered in:** REQ-RAG-004 character bible ("degrades without an embedding model" path)
- **Workaround:** broad try/catch around every TechieRag call and a keyword match over the stored entries
- **Suggested fix:** a typed `TechieRagEmbeddingUnavailableException`, or a health check or `TryX` method

#### Detail

The character bible keeps per-character notes in Postgres (`"CharacterBibleEntry"`, owner and character scoped) and also indexes them into PgVector through TechieRag (`UsePgVector` on the app's Postgres connection, `RagModule`) for script-assist search. Prompt Studio (ADR-013) builds a fresh `TechieRagBuilder` client per call from the picked registry row's endpoint, key and model, because 1.0.5's shared client has no per-call endpoint override; a temporary `UseSqliteVec` store satisfies `Build()` and is never used. `ILlmProvider.ChatAsync` for multi-turn text is present at 1.0.5 and matches the reference.

> **Reply from TechieRag, 2026-11-19 — fixed for the next release (`TechieRag#REQ-RAG-170`).** A stopped or unreachable embedding service (connection refused, host not found, TLS failure) or one that does not answer in time now throws `EmbeddingUnavailableException` (namespace `TechieRag.Models`, with `ProviderName`) from every built-in HTTP embedding provider: Ollama, LM Studio, OpenAI-compatible, Azure OpenAI, Gemini, Cohere and the generic HTTP one. It reaches the caller of `IngestTextAsync`, `IngestAsync` and `SearchAsync`. It is an `HttpRequestException`, so your existing broad `catch` keeps working; narrow it to `catch (EmbeddingUnavailableException)` for the keyword fallback. A service that answers with an error status (a bad key, a missing model) still throws a plain `HttpRequestException` with its `StatusCode`, and your own cancellation stays a cancellation. `InitializeAsync` makes no embedding call, so it does not throw for a stopped Ollama. **Proving tests:** `REQ-RAG-170 StoppedOllamaIsReportedAsUnavailable` (your repro: Ollama on a closed port, then ingest and search), `AnsweredErrorIsNotUnavailable`, `TimeoutIsUnavailableButCancellationIsNot`. The type does not exist on 1.2.0.

### TR-RAG-005 — The reference says `UseSqliteVec` takes a connection string, but 1.1.5 takes a file path — **fixed upstream 2026-11-19, ships in the next TechieRag release, not yet re-checked here**

Rewritten 2026-11-15 against 1.1.5. Most of the July entry is answered by the XML notes that ship in the package (`TechieRag.xml`): the store needs no native extension (an exact cosine scan in managed code, the same on Mac Catalyst), and it creates two tables, `Documents` and `Chunks`. What is still wrong is the reference document.

- **Severity:** minor
- **Blocks:** no — TrStudio passes a bare file path, which works, and the work carried on
- **Repro:** a `net10.0` console app referencing only TechieRag 1.1.5: `new TechieRagBuilder().UseOllama().UseSqliteVec("Data Source=" + path).Build().ListDocumentsAsync()`, then the same with the bare `path`
- **Expected:** the form the reference shows works: `.UseSqliteVec("Data Source=app.db")` (TechieRag-AI-Reference.md §9 example) and the table row "`UseSqliteVec(connectionString)` — SQLite with vec extension"
- **Actual:** the `Data Source=` form throws `SqliteException: SQLite Error 14: 'unable to open database file'`; the bare path works and creates `Documents` and `Chunks`. The XML note names the argument `databasePath`, "used exactly as given", and no vec extension is loaded
- **Encountered in:** REQ-RAG-007 (character-bible search on the local store), re-check of 15 Nov 2026
- **Workaround:** none needed; TrStudio passes `TrStudio.vectors.db`'s path
- **Suggested fix:** in the reference, name the argument a file path, drop "with vec extension", fix the §9 example, and add the two table names; or accept both forms

> **Reply from TechieRag, 2026-11-19 — fixed for the next release (`TechieRag#REQ-RAG-167`).** Both forms now open the file, and the reference row is corrected. Tests `REQ-RAG-167 ConnectionStringFormOpensTheNamedFile` and `ReferenceDescribesTheStoreAsShipped` fail on 1.2.0, pass now.

### TR-RAG-006 — A SQLite-only desktop app still carries the PostgreSQL, Qdrant and Azure client packages — **fixed upstream 2026-11-19, ships in the next TechieRag release, not yet re-checked here**

Rewritten 2026-11-15 against 1.1.5: unchanged.

- **Severity:** minor
- **Blocks:** no — the packages are unused at run time, and the work carried on
- **Repro:** a `net10.0` console app whose only package is TechieRag 1.1.5, then `dotnet list package --include-transitive`
- **Expected:** a project that uses only the SQLite store and an OpenAI-compatible model brings in neither PostgreSQL, Qdrant nor Azure clients
- **Actual:** `Npgsql` 10.0.1, `Pgvector` 0.3.2, `Qdrant.Client` 1.16.1 (with `Grpc.Net.Client`, `Grpc.Core.Api`, `Grpc.Net.Common` 2.71.0) and `Azure.AI.OpenAI` 2.1.0 come in as hard dependencies of `techierag.nuspec` 1.1.5; 8 files, about 4 MB, land in the output folder
- **Encountered in:** REQ-NFR-016 (one desktop app), re-check of 15 Nov 2026
- **Workaround:** none needed; the app is larger than it has to be
- **Suggested fix:** move the stores and clients into `TechieRag.PgVector`, `TechieRag.Qdrant` and `TechieRag.Azure`, as `TechieRag.Embedded` and `TechieRag.Local` already are

> **Reply from TechieRag, 2026-11-19 — fixed for the next release (`TechieRag#REQ-RAG-168`), as suggested.** The PostgreSQL stores are in a new package, `TechieRag.PgVector`, and `QdrantStore` in `TechieRag.Qdrant`; the Azure OpenAI embedding provider now speaks plain HTTP, so the Azure SDK is gone without a third package. Names and calls are unchanged, so **TrStudio adds `TechieRag.PgVector` (for `UsePgVector` in `RagModule`) and changes no code**; without it `Build()` names the package. **Proven:** a console app whose only package is a packed next-release TechieRag lists none of Npgsql, Pgvector, Qdrant.Client, Grpc.*, Azure.*, OpenAI or System.ClientModel, nor their files. Tests: `REQ-RAG-168 CorePackageCarriesNoServerClients` (fails with 1.2.0's packages), `StoresArePackagesOfTheirOwn`, `BuilderFindsTheStorePackageByName`, `MissingPackageIsNamed`, `AzureEmbeddingSpeaksHttpItself`.

### TR-RAG-007 — The usage record has no provider balance, and nothing refuses a call the balance cannot pay — **one fault fixed upstream 2026-12-26; the balance controls wait on the owner (Decision 8)**

- **Status:** split — the unpriced-call fault fixed upstream 2026-12-26 (TechieRag REQ-RAG-164 Verified), ships in the next release; the balance, times and refusal are new and wait on the owner. (Copied into this file on 2026-12-26 from the report the owner supplied).
- **Severity:** major
- **Blocks:** no
- **Repro:** a chat call through `ILlmProvider.ChatAsync` or `CompleteAsync` on a paid provider; read `LlmResponse.Usage`. It carries tokens, model name and an estimated cost, and no balance before or after the call, no moment the request went or the answer came, and no way to stop a call the account cannot pay.
- **Expected:** for every provider, the usage record carries the provider's balance just before and just after the call with its unit and source, the sent and received moments and the time taken; where a provider gives no balance the record says "not given by the provider", never zero. Before sending, a call whose expected price is above the balance is refused with a plain message saying how much is missing.
- **Actual:** token counts and an estimated cost only; a short balance shows up only as the provider's own error (Venice: 402 INSUFFICIENT_BALANCE) after the request has gone.
- **Suggested fix:** an optional `IProviderBalanceSource` per provider, `Usage.BalanceBefore`, `Usage.BalanceAfter`, `Usage.RequestSentUtc`, `Usage.AnswerReceivedUtc`, and a refusal checked before sending.

> **Reply from TechieRag, 2026-12-26 — split in two: one fault fixed on the existing requirement, the balance controls put to the owner.**
>
> **The new part (not built).** The balance before and after, its unit and source, the sent and received moments, and a refusal before sending are new capability. No requirement asks for them today, so nothing of this is built. They are Decision 8 on TechieRag's decision page. What exists now: `BudgetEnforcingLlmProvider` refuses a call on a token or cost budget you set, not on the provider's balance. A Venice 402 already reaches you as `LlmHttpException` with the status, the body and Venice's own message (REQ-RAG-134).
>
> **The fault on an existing requirement:** see the next reply.

> **Reply from TechieRag, 2026-12-26 — the fault is fixed, ships in the next release (`TechieRag#REQ-RAG-164`).** The `Usage` returned by a call now carries its price when the model has one (the built-in table, or your configured price when usage tracking is on) and `IsPriceKnown = false` when it has none. A usage with tokens and no cost never reads as $0. A total over several calls (agent loop, flow) is not known when any call in it is not, and a cost you write onto a call's usage yourself counts as known. **Proving tests**, written before the fix: `REQ-RAG-164 CallOnUnpricedModelSaysPriceNotKnown` (a stand-in server answers "Hi" with token counts for a model with no price; both `ChatAsync` and `CompleteAsync` give a usage that says price not known, not $0), `CallOnClaudeModelCarriesListPrice`, `ConfiguredPriceReachesTheCallUsage`, `ModelOverrideIsPricedAsItself`, `StreamedUsageOnUnpricedModelSaysPriceNotKnown`, `UnpricedUsageNeverReadsAsFree`, `HostCostOnUnpricedCallIsKnown`, `HostCostOverBuiltInPriceStands`. The verifier marked the row Verified on 26 Dec. Note: a call to a free local model (Ollama, LM Studio, the built-in model) now reads "price not known" rather than $0, because nothing prices it. The balance controls are unchanged by this: still Decision 8.

### TR-RAG-008 — A picture cannot be made from kept pictures, only from a line of text — **open, new capability, with the owner**

- **Status:** open — new capability, put to the owner on TechieRag's decision page; nothing built. (Copied into this file on 2026-12-26 from the report the owner supplied).
- **Severity:** major
- **Blocks:** no
- **Repro:** `new PictureRequest { Prompt = "...", OutputPath = "a.png" }` has no property for a reference picture; `GeneratePictureAsync` passes only the prompt, size, steps, guidance and seed to stable-diffusion.cpp.
- **Expected:** a picture request can take one or more pictures that the new picture follows, so the same face and clothes come back in every scene.
- **Actual:** only text in; each picture is a new face.
- **Suggested fix:** `PictureRequest.Pictures` (paths, in order) with a strength value, carried to the engine's image-to-image or reference-image input, and a picture model that supports it.

> **Reply from TechieRag, 2026-12-26 — new capability, put to the owner; nothing built tonight.** Your reading of the code is right. The picture bridge hands the engine one model file and the prompt, size, steps, guidance and seed, nothing else (`native/sd/techierag_sd.cpp`). The stable-diffusion.cpp source TechieRag carries already takes a starting picture with a strength (`init_image`, `strength`) and reference pictures (`ref_images`); neither is passed through. SD-Turbo is a text-to-picture model, so a model that follows reference pictures also needs choosing. No requirement asks for reference pictures today. This is Decision 5 on TechieRag's decision page, with its own choices, apart from Decisions 2 (editing) and 3 (a second video model).

### TR-RAG-009 — Only one picture model can be named, and FLUX.2 klein cannot be — **open, new capability, with the owner**

- **Status:** open — new capability, put to the owner on TechieRag's decision page; nothing built. (Copied into this file on 2026-12-26 from the report the owner supplied).
- **Severity:** minor
- **Blocks:** no
- **Repro:** `MediaModel` lists `SdTurbo` and `MiniMaxH3Talking`; `GeneratePictureAsync` loads `Folders[0]` as one model file, so a model whose text encoder and picture decoder are separate files (klein4b-distilled, qwen_3_4b, flux2-vae) cannot be run.
- **Expected:** the picture models the app already uses on this Mac can be named, each with its separate files.
- **Actual:** SD-Turbo only, best at 512 x 512.
- **Suggested fix:** a `MediaModel` for FLUX.2 klein whose request passes the encoder and decoder files to the engine.

> **Reply from TechieRag, 2026-12-26 — new capability, put to the owner; nothing built tonight.** Right: the bridge sets only the engine's single `model_path`. The carried engine has separate inputs for the parts (`diffusion_model_path`, `llm_path`, `vae_path`) and FLUX.2 klein code of its own, so a model in three files is a change on TechieRag's side, not the engine's. It is not built, proven or measured on this Mac, and no local manifest gives the files' sizes, so none is quoted here. This is Decision 6 on TechieRag's decision page.

### TR-RAG-010 — No silent shot that moves from a first picture to a last picture — **open, new capability, with the owner**

- **Status:** open — new capability, put to the owner on TechieRag's decision page; nothing built. (Copied into this file on 2026-12-26 from the report the owner supplied).
- **Severity:** major
- **Blocks:** no
- **Repro:** `MediaModel.MiniMaxH3Talking` fetches the Ref2VA form only ("the FL2VA transformer is not fetched"); `VideoRequest.Pictures` are references, not the first and last frame.
- **Expected:** a video request can give the exact first picture and last picture of a shot and get the movement between them, with no speech.
- **Actual:** only the talking form; the engine always writes a clip with sound.
- **Suggested fix:** a `MediaModel` for H3's FL2VA form and `VideoRequest.FirstPicture` / `LastPicture`, with a way to ask for no sound.

> **Reply from TechieRag, 2026-12-26 — new capability, put to the owner; nothing built tonight.** Right. The installed talking model shares its tokenizer, text encoder and the video and sound decoders with the FL2VA form (they sit in the `FL2VA` folder on this Mac), but the FL2VA transformer itself was never fetched. Running FL2VA therefore needs a download, and no local manifest gives that transformer's size, so none is quoted here; the size would be listed for the owner's yes before anything is fetched. This is Decision 7 on TechieRag's decision page, kept apart from Decision 3 (a different video model).

### TR-RAG-011 — Nothing says whether a model's files are all in place, or how big they are, without downloading — **open, new capability, with the owner**

- **Status:** open — new capability, put to the owner on TechieRag's decision page; nothing built. (Copied into this file on 2026-12-26 from the report the owner supplied).
- **Severity:** minor
- **Blocks:** no
- **Repro:** the only public calls are `GetModelDirectory` (a folder name) and `EnsureModelAsync` (downloads whatever is missing); `HuggingFaceDownloader.ListAsync`, which knows each file's size, is internal.
- **Expected:** a call that returns, without downloading, each file of a model with its size and whether it is already in place and checked.
- **Actual:** a screen cannot say "installed" or "144 GB to download" before a button that starts the download.
- **Suggested fix:** `MediaGenerator.GetModelStatusAsync(MediaModel)` returning each file's path, size and in-place flag.

> **Reply from TechieRag, 2026-12-26 — the status call is new and put to the owner; one finding on the existing download check is put to the owner too.** A public call that lists a model's files with their sizes and in-place flags without downloading is new capability; no requirement asks for it, so it is not built. It is Decision 9 on TechieRag's decision page. Note that the sizes come from Hugging Face's file list, so the call would need the network even though it downloads nothing.
>
> While checking, one gap was found against the existing download requirement (REQ-RAG-181, "each file checked by size and SHA-256"): Hugging Face gives a SHA-256 only for its large files, so the small ones (a `config.json`, for example) are checked by size alone (`HuggingFaceDownloader.cs`, the listing and the check), and a file already in place is checked by size, not hashed again. The requirement cannot be met as written for the small files, so this is put to the owner in Decision 9 rather than changed tonight.
>
> What works today: `EnsureModelAsync` reports the total of the files still to fetch through `IProgress<MediaProgress>` before the first byte, and a second call downloads nothing when every file is in place.
