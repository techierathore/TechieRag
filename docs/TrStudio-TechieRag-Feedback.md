# TechieRag feedback — found while building TrStudio

| | |
|---|---|
| App | TrStudio |
| Upstream | TechieRag |
| Updated | 2026-11-19 (copy created in the TechieRag repository from TrStudio's `docs/TrStudio-TechieRag-Feedback.md` of 2026-11-15; TR-RAG-002 to TR-RAG-006 answered under each entry: fixed for the next TechieRag release); 2026-12-24: the section "What TrStudio must call for pictures and talking video" added by TechieRag (BRD-235 to BRD-240); 2026-12-24 10:05: that section now takes `TechieRag.Media` as a package and lists the steps from 1.1.5 (BRD-241) |

## Summary

6 entries: 0 blocking, 0 open; TR-RAG-001 fixed upstream in 1.1.7; TR-RAG-002 to TR-RAG-006 fixed upstream on 2026-11-19 for the next TechieRag release, not yet re-checked here. With that release TrStudio adds the `TechieRag.PgVector` package (TR-RAG-006).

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
