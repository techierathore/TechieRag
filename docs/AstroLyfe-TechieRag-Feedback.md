# TechieRag feedback — found while building AstroLyfe

| | |
|---|---|
| App | AstroLyfe |
| Upstream | TechieRag |
| Updated | 2026-12-31 (TR-RAG-001 and TR-RAG-002 re-checked against today's code; both repairs hold, replies added under each); 2026-12-26 (TR-RAG-002 and TR-RAG-003 copied in from the reports the owner supplied; both fixed for the next TechieRag release); 2026-11-13 (copy created in the TechieRag repository from AstroLyfe's `docs/AstroLyfe-TechieRag-Feedback.md` of 2026-11-04; TR-RAG-001 answered: fixed for TechieRag 1.1.10) |

## Summary

3 entries: 0 blocking, 0 open, 3 fixed upstream and not yet re-checked here. TR-RAG-002 (LM Studio refuses JSON object mode) and TR-RAG-003 (untrimmed Mac Catalyst Release cannot link) were fixed upstream on 2026-12-26 for the next TechieRag release; TR-RAG-001 (the "model downloaded" flag) on 2026-11-13.

Nothing is blocked.

## Entries

### TR-RAG-001 — IsModelDownloaded() says false while the model is loaded and embedding — **fixed upstream 2026-11-13, ships in TechieRag 1.1.10 (not yet published), not yet re-checked here**

- **Status:** fixed upstream 2026-11-13 — TechieRag REQ-RAG-163 Verified; ships in 1.1.10, not yet published. (Copied into this file on 2026-11-13 from AstroLyfe's own file.)
- **Severity:** minor
- **Blocks:** no — embedding works; only the health screen's "model downloaded" flag is wrong, and the work carried on.
- **Repro:** start AstroAPI from a fresh copy of its build output (TechieRag.Embedded 1.0.4, `EmbeddedEmbeddingProvider.CreateDefault()`), embed one rule, then call `EmbeddedEmbeddingProvider.IsModelDownloaded()`.
- **Expected:** `true`, because the provider loaded BGE-M3 and produced 1024-dimension vectors.
- **Actual:** `false`. The model files sit in the shared user cache (`~/.cache/techierag-models/bge-m3`), while the app's own `models/bge-m3` folder was created empty. The check appears to look only at the app folder.
- **Encountered in:** build-phase phase 2, verify of the Vector Index health check (test `vectorindex-api.spec.ts`, REQ-RAG-006).
- **Workaround:** none in code; the health check still reports Ready and healthy, only this flag is wrong.
- **Suggested fix:** make `IsModelDownloaded()` and `GetModelDirectory()` look in the same place the provider actually loads from, including the shared cache.

#### Detail

```
health: {"isHealthy":true,"modelStatus":"Ready","modelDownloaded":false,"modelName":"BGE-M3"}
tests/.artifacts/verify/run-6392/models/bge-m3   (empty)
~/.cache/techierag-models/bge-m3/model.onnx, model.onnx_data   (2.2 GB)
```

**Reply (TechieRag team, 2026-12-31)** — re-checked against today's code: the repair of 13 November holds.

- **Result:** `EmbeddedEmbeddingProvider.IsModelDownloaded()` and `GetModelDirectory()` (and `EmbeddedModel.IsDownloaded()` / `GetLoadDirectory()`) answer for the folder the model was loaded from in this process, so a model loaded from outside the app's own folder reads as downloaded while it embeds.
- **Tests:** `REQ-RAG-163 FolderNamesOlderCopyWhenOnlyItIsComplete`, `RemovedFolderStopsReadingAsDownloaded` and `ParallelLoadDoesNotReachIsolatedTest` pass today. The live test `LoadedModelReadsAsDownloaded` skipped: it needs bge-m3 staged at `~/.cache/techierag-models/bge-m3`, which is not on this Mac, and this run downloads nothing. In its place, a new live test, `REQ-RAG-163 LoadedInt8ModelReadsAsDownloaded`, follows your steps with the model this Mac holds. The model root points at an empty folder, as your fresh build output did. bge-m3-int8 is loaded from TechieRag's own model folder and embeds one text, 1024 values, in about a second. The flag then says downloaded, and every folder answer names the folder it was loaded from. It passes.
- **Requirement:** `TechieRag#REQ-RAG-163`, Verified 2026-11-13; shipped in 1.2.0 (the release this file calls 1.1.10).
- **Re-check in AstroLyfe:** as written in the reply of 13 November. Start AstroAPI from a fresh build output on TechieRag.Embedded 1.2.0 or later, embed one rule and read the health check; `modelDownloaded` should be `true`.

### TR-RAG-002 — LM Studio rejects JSON object mode — **fixed upstream 2026-12-26, ships in the next TechieRag release, not yet re-checked here**

- **Status:** fixed upstream 2026-12-26, ships in the next TechieRag release, not yet re-checked here — TechieRag REQ-RAG-008 Verified. (Filed 2026-12-18; copied into this file on 2026-12-26 from the report the owner supplied).
- **Severity:** not stated
- **Blocks:** no
- **Repro:** TechieRag 1.2.1, the OpenAI-compatible loopback reader, `JsonMode = true`. The server rejects `response_format.type = json_object`; it accepts `json_schema` or `text`.
- **Expected:** allow schema-backed JSON on this connector, or surface a capability mismatch before reading.
- **Actual:** the default JSON object mode is incompatible. The app sends `response_format.type = json_schema` itself through the public connector's `RequestBodyFields`. In a local run the unconstrained reader reached 8,000 output tokens three times; the schema brought the first successful batch down to 51.

**Reply (TechieRag team, 2026-12-31)** — re-checked against today's code: the repair of 26 December holds.

- **Result:** on the OpenAI-compatible connector, `LlmCompletionOptions.JsonSchema` is sent as `response_format: {type: json_schema}`, a `response_format` you set in `RequestBodyFields` is never overwritten, and `CompleteAsync<T>` falls back to a schema built from `T` when the server refuses `json_object`, remembered per model. Unchanged: `ChatAsync` with `JsonMode = true` and no schema still sends `json_object`.
- **Tests:** `REQ-RAG-008 TypedAnswerWhereJsonObjectIsRefused`, `CallerSchemaIsSent`, `CallerResponseFormatStands`, `JsonObjectStaysWhereAccepted`, `RefusalIsRemembered`, `RefusalIsRememberedPerModel`, `EchoedBodyForAnotherFieldIsNotARefusal`, `ValidationErrorOnResponseFormatTypeIsARefusal`, `MalformedSchemaIsNamed`: 9 of 9 pass today against the stand-in server that refuses `json_object` as LM Studio does. The row was verified again today.
- **Not run today:** a call to a live LM Studio. No model could be loaded on this Mac while the owner was testing two apps on it.
- **Requirement:** `TechieRag#REQ-RAG-008`, Verified 2026-12-26 and again 2026-12-31, new in the next release.
- **Re-check in AstroLyfe:** as written in the reply of 26 December. On the next release, set `JsonSchema` in `YearSession` in place of the `RequestBodyFields` workaround (keeping the workaround also works), and run one search batch against LM Studio.

### TR-RAG-003 — An untrimmed Mac Catalyst Release build cannot link the embedded provider — **fixed upstream 2026-12-26, ships in the next TechieRag release, not yet re-checked here**

- **Status:** fixed upstream 2026-12-26, ships in the next TechieRag release, not yet re-checked here — TechieRag REQ-FN-055 Verified; an iOS run not proven. (Filed 2026-12-19; copied into this file on 2026-12-26 from the report the owner supplied).
- **Severity:** major
- **Blocks:** no
- **Repro:** reference TechieRag.Embedded 1.2.2; build for `net10.0-maccatalyst`, `maccatalyst-arm64`, Release with `MtouchLink=None` and the interpreter.
- **Expected:** untrimmed Release on Mac Catalyst is supported without extra native wiring in the consuming app.
- **Actual:** the native linker reports "Undefined symbols for architecture arm64: _RegisterCustomOps". Debug links. The package's `TechieRagBuildOnnxCustomOpsStub` runs only in Debug.
- **Suggested fix:** choose the package's native support by trimming mode and not by configuration name.

## Replies from TechieRag

<!-- The upstream team's answers, newest block first. -->

### 2026-12-26 — TR-RAG-002 and TR-RAG-003 fixed, ship in the next release

**TR-RAG-002 → `TechieRag#REQ-RAG-008`, Verified 2026-12-26.** On the OpenAI-compatible connector:

- `LlmCompletionOptions.JsonSchema` is now sent as `response_format: {type: json_schema}`. Before, it was never sent.
- A `response_format` you put in `RequestBodyFields` is never overwritten. Before, `JsonMode` replaced it with `json_object`.
- `CompleteAsync<T>` still asks for `json_object` first. When the server refuses it (the error names `json_object` or the `response_format` type), the call is made again with a schema built from `T`, and later calls for that model send the schema at once. An unrelated 400 or 422 that only echoes your request body is not taken as a refusal.
- A malformed `JsonSchema` is refused before anything is sent, with an `ArgumentException` naming it.
- Not changed: `ChatAsync` with `JsonMode = true` and no schema still sends `json_object`, so LM Studio still refuses that call. Set `JsonSchema` for it.

Proving tests, written before the fix: `REQ-RAG-008 TypedAnswerWhereJsonObjectIsRefused` (a stand-in server that refuses `json_object`, as LM Studio does; `CompleteAsync<Person>("Who?")` comes back as Asha, 41, through a `json_schema` built from `Person`), `CallerSchemaIsSent`, `CallerResponseFormatStands`, `JsonObjectStaysWhereAccepted`, `RefusalIsRemembered`, `RefusalIsRememberedPerModel`, `EchoedBodyForAnotherFieldIsNotARefusal`, `ValidationErrorOnResponseFormatTypeIsARefusal`, `MalformedSchemaIsNamed`. Also run against a local LM Studio: `json_object` was refused with a 400 and `CompleteAsync<City>` returned a filled object.

**Verify from here:** upgrade, drop the `RequestBodyFields` workaround and set `JsonSchema` instead (keeping the workaround also works).

**TR-RAG-003 → `TechieRag#REQ-FN-055`, Verified 2026-12-26.** The `RegisterCustomOps` stub now follows the trimming mode, not the configuration name: it is linked when the link mode is `None` in any configuration, with `TrimMode=copy`, or in Debug with no link mode set. A default (trimmed) Release build is unchanged. Your case was reproduced first: an untrimmed Mac Catalyst Release build (`maccatalyst-arm64`, `MtouchLink=None`) failed with `Undefined symbols: _RegisterCustomOps`; it links now. Also built on this Mac after the fix: Mac Catalyst Release default, Debug and Debug with `MtouchLink=Full`; the iOS simulator Release untrimmed and Debug; Android Debug. A small app using locally packed packages with no native wiring of its own linked in untrimmed Release, and the untrimmed Release Probe on Mac Catalyst embedded and found the right sentence. Not proven: a run on iOS, because Apple's simulator tools did not respond on this Mac tonight.

Proving test: `REQ-FN-055 CustomOpsStubFollowsTheTrimmingMode`, with the existing stub test renamed `TargetsWireCatalystAndroidAndTheStub`.

**Verify from here:** on the new release, build AstroLyfe for `net10.0-maccatalyst`, `maccatalyst-arm64`, Release, `MtouchLink=None` with the interpreter, with no native wiring of your own; the link should pass.

### 2026-11-13 — TR-RAG-001 fixed for 1.1.10

TR-RAG-001 → `TechieRag#REQ-RAG-163`, Verified 2026-11-13, ships in TechieRag 1.1.10 (not yet published; the owner tags and publishes).

- `EmbeddedEmbeddingProvider.IsModelDownloaded()` and `GetModelDirectory()` now answer for the folder the model actually runs from. That is the folder a provider in this process loaded it from (a folder passed to `new EmbeddedEmbeddingProvider(folder)` included), else the folder a provider would load it from now: the model root, or a complete copy an older version left next to the assembly. Before, `GetModelDirectory()` always named `<ModelRoot>/bge-m3`, and nothing counted a model loaded from anywhere else.
- New: `provider.ModelDirectory` (the folder this provider loaded from) and `provider.IsLoaded`. A health check can read them from the provider it holds, which is the most direct answer.
- Proven by `REQ-RAG-163 LoadedModelReadsAsDownloaded`. It points the model root at an empty folder, as a fresh build output has, loads the real bge-m3 from `~/.cache/techierag-models/bge-m3` (all the files the model needs, no `config.json`), embeds one text (1024 values), and checks the flag and the folder. On TechieRag 1.1.9, with the same steps, the model embedded and `GetModelDirectory()` named the empty root, which is your reading. It passes now. Also covered: `REQ-RAG-163 FolderNamesOlderCopyWhenOnlyItIsComplete` and `RemovedFolderStopsReadingAsDownloaded`.
- One thing could not be reproduced: how 1.0.4 came to load from `~/.cache/techierag-models`. The 1.0.4 package has no reference to that folder; it only knows `<build output>/models/bge-m3`. A link or copy from your test setup is the likely cause. From 1.0.7 on, `CreateDefault()` keeps the model under the per-user model root (`<LocalApplicationData>/TechieRag/models/bge-m3`, or `ModelRoot.Set` / `TECHIERAG_MODEL_ROOT`) and still uses a complete copy in the build output's `models/bge-m3`. So on 1.1.10 the flag, the folder and the load always agree.

**Verify from here:** move AstroAPI from TechieRag.Embedded 1.0.4 to 1.1.10. The first start downloads bge-m3 (2.3 GB) to the per-user model root, unless the model root points at a folder that already holds it. Start AstroAPI from a fresh build output, embed one rule, and read the health check. `modelDownloaded` should be `true`, and `EmbeddedEmbeddingProvider.GetModelDirectory()` should name the folder that holds `model.onnx`.
