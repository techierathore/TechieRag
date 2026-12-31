# TechieRag feedback — found while building Kal

| | |
|---|---|
| App | Kal |
| Upstream | TechieRag |
| Updated | 2026-12-31 (copy created in the TechieRag repository from Kal's `docs/Kal-TechieRag-Feedback.md` of 2026-12-30, with the two entries answered today: TR-RAG-003 and TR-RAG-005, both fixed for the next TechieRag release) |

## Summary

2 entries copied here: 0 blocking. TR-RAG-003 (an app cannot ask whether a local model is downloaded, or fetch it without loading it) and TR-RAG-005 (loading the vision model writes into its model folder) were fixed upstream on 2026-12-31 for the next TechieRag release, not yet re-checked in Kal.

Nothing is blocked. Kal's file holds three more entries, TR-RAG-001, TR-RAG-002 and TR-RAG-004; they stay open and have no copy here yet.

## Entries

<!-- Copied from Kal's own file with the text unchanged; IDs are Kal's and are never renumbered. -->

### TR-RAG-003 — An app cannot directly ask whether a local model is downloaded, or fetch it without loading it — **fixed upstream 2026-12-31, new in the next release, not yet re-checked here**

- **Status:** fixed upstream 2026-12-31, new in the next release, not yet re-checked here — TechieRag REQ-RAG-204 Verified. (Copied into this file on 2026-12-31 from Kal's own file.)
- **Severity:** minor
- **Blocks:** no — Kal asks the provider for its terms and treats zero bytes to transfer as present; the work carried on.
- **Repro:** with `TechieRag.Local` 1.2.2, `LocalModel.Phi35VisionInstruct.Variants` and `.GetDirectory(...)` do not compile from an app (CS1061, not public), and `LocalModelFormat` is inaccessible (CS0122).
- **Expected:** `IsDownloaded()` on `LocalModel`, as `EmbeddedModel` has, and a public call that downloads and verifies without loading the model into memory.
- **Actual:** presence is only visible as `LocalLlmProvider.GetTerms().DownloadBytes == 0`; the public way to fetch is `LoadAsync`, which also loads about 3.2 GB of weights.
- **Encountered in:** Kal, Review photo reading (BRD-40, BRD-97).
- **Workaround:** `GetTerms().DownloadBytes` for presence and size; `LoadAsync` then dispose for the fetch.
- **Suggested fix:** add public `LocalModel.IsDownloaded()`, `GetPendingBytes()` and `DownloadAsync(...)`.

**Reply (TechieRag team, 2026-12-31)** — fixed as you suggested, new in the next release.

- **Result:** `LocalModel` has three new public calls (`src/TechieRag.Local/LocalModel.cs`):
  - `bool IsDownloaded()`: every final file the model loads is in its folder at its pinned size; a `.part` file, even at full length, does not count (amended the same day). For a folder model (`FromFolder`) that means `genai_config.json` and every file it names, as final files. It reads file sizes only: no network, no load, nothing written.
  - `long GetPendingBytes()`: the bytes a download would still fetch, with an interrupted download's `.part` file counted only for its remainder. It is the same figure `LoadAsync` reports before its first byte. It returns -1 for a model named on Hugging Face, or a LoRA adapter, that was never resolved on this computer, whose file list cannot be known without the network. `GetTermsAsync()` gives it there: it now resolves the adapters too and counts their bytes, without downloading, and `GetPendingBytes()` answers from then on. A folder model answers 0 when complete, else -1.
  - `Task DownloadAsync(LocalLlmOptions? options = null, CancellationToken cancellationToken = default)`: the terms first (`TermsAccepted` or `ConfirmTermsAsync`), then the resumable download and the SHA-256 check of each file, through the same `LocalModelStore` a load uses. It does not load the model. A later `LoadAsync` finds it ready, and a second call fetches nothing. `DownloadProgress` reports as it does for the provider.
  - A GGUF model with LoRA adapters: all three count each adapter as loading does, with its own terms, download and SHA-256 check (amended the same day).
  - `Variants`, `GetDirectory` and `LocalModelFormat` stay internal; these three calls replace the need for them.
- **Tests:** `REQ-RAG-204 DownloadedAndPendingBytesAreReadFromDisk`, `DownloadFetchesAndVerifiesWithoutLoading` and `VisionModelOnThisMacReadsAsDownloaded` (Phi-3.5 vision as it stands in this Mac's model folder: downloaded, 0 bytes pending). Before the change they did not compile, with the same CS1061 as your repro; after it they pass. Added the same day: `FullPartFileIsNotDownloaded` (a full-length or longer `.part` without its final file) and `MissingAdapterIsCounted` (base model in place, one adapter missing: not downloaded, the adapter's bytes pending, then fetched by `DownloadAsync`) failed before the amendment and pass after it. Then `FolderModelCountsFinalFilesOnly` (a folder holding only a `.part` file: not downloaded, -1) and `TermsResolveTheAdapters` (an adapter never resolved: -1, then `GetTermsAsync()` counts its bytes) failed before the last amendment and pass after it. Whole Local suite: 216 passed, 14 skipped (live model runs left out).
- **Requirement:** `TechieRag#REQ-RAG-204` (BRD-305), Verified 2026-12-31.
- **Re-check in Kal:** on the next release, replace `GetTerms().DownloadBytes == 0` with `LocalModel.Phi35VisionInstruct.IsDownloaded()`, and the size shown with `GetPendingBytes()`. Replace "`LoadAsync` then dispose" with `await LocalModel.Phi35VisionInstruct.DownloadAsync(new LocalLlmOptions { ConfirmTermsAsync = …, DownloadProgress = … })`. Memory should stay low during the fetch, because nothing is loaded.

### TR-RAG-005 — Loading the vision model writes into its model folder — **fixed upstream 2026-12-31, new in the next release, not yet re-checked here**

- **Status:** fixed upstream 2026-12-31, new in the next release, not yet re-checked here — TechieRag REQ-RAG-205 Verified. (Copied into this file on 2026-12-31 from Kal's own file.)
- **Severity:** minor
- **Blocks:** no — the write is TechieRag's own marker; Kal never writes there.
- **Repro:** load `phi-3.5-vision-instruct-onnx` from `~/Library/Application Support/TechieRag/models/`; the folder's `.techierag-verified` is rewritten.
- **Expected:** reading a model leaves its folder unchanged, so a read-only check stays read-only.
- **Actual:** the marker file is rewritten on each load.
- **Encountered in:** Kal reader measurement, 2026-12-30.
- **Workaround:** none needed.
- **Suggested fix:** write the marker only when it is missing or stale, and document it.

**Reply (TechieRag team, 2026-12-31)** — fixed as you suggested, new in the next release.

- **Result:** each load checks the folder against `.techierag-verified` and hashes only a file the mark does not vouch for. It used to rewrite the mark at the end of every check, even when nothing had been hashed. Now it writes the mark only when a file had to be checked (`LocalModelStore.VerifyAsync`, `src/TechieRag.Local/LocalModelStore.cs`). A load of a verified model leaves every file in its folder untouched, the mark included. This is written in the AI reference, beside the download calls.
- **Tests:** `REQ-RAG-205 VerifiedFolderIsNotWritten` (a verified folder is checked again, by the verify step alone and through the load's own `EnsureAsync`; the mark keeps its time and its text, and no file changes) failed before the change, with the mark rewritten at the time of the run, and passes after it. `REQ-RAG-205 UncheckedFileIsStillMarked` keeps the first check: a file with no mark is hashed and the mark is written.
- **Requirement:** `TechieRag#REQ-RAG-205` (BRD-306), Verified 2026-12-31.
- **Re-check in Kal:** on the next release, note the modified time of `phi-3.5-vision-instruct-onnx/.techierag-verified`, load the reader twice, and read the time again; it should not have changed. The first load after the upgrade also leaves it as it is, because the mark on this Mac already vouches for every file.
