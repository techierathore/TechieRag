# TechieRag — decisions I need from you

| | |
|---|---|
| App | TechieRag |
| Written | 2026-12-24 |
| Waiting on | Decisions 2 to 9 and 11 to 14 (2 to 4 added 2026-12-25, 5 to 13 added 2026-12-26, 14 added 2026-12-30). Decision 1 was answered on 2026-12-24 and is handled as a separate job. Decision 10 was answered A on 2026-12-26. |

## What happened

On 24 December your merge to main (run 51622599539) published no package: GitHub had no free Mac for the TechieRag.Media job. That is fixed: the seven other packages publish without the Mac, and a new workflow retries a Mac job that got no machine.

One thing is left that is yours to choose. The same push to main also starts the Probe workflow, and its iOS and Mac Catalyst builds each want a macos-26 machine too. So every merge asks GitHub for three Macs at once, and tonight only one came. The same Probe builds already ran, green, on the pull request before you merged. Whether main should build them a second time is about what you want the main page to prove, so it is your call.

On 25 December you asked for video editing and for room to add new video models. Both are in the Architecture page's roadmap, built only after your answer.

On 26 December nine reports from four apps were answered. Five faults under rules already written were fixed, and the verifier marked all five Verified (REQ-RAG-008, 060, 069, 164 and REQ-FN-055; the last has no iOS run yet). The builder changed the memory and sign-in code before writing their tests. Later sign-in checks caught faults in the first fix. The new requests from TrStudio, a limit the written rule gets wrong, and the release number are below. Nothing of them was built.

## What I need you to decide

### 1. Should a merge to main build the Probe's iOS and Mac Catalyst heads again?

The Probe's two Apple builds run on the pull request and again on the push to main. Running them only on the pull request leaves the one Mac a merge needs to the package job.

| Option | What happens | What it costs |
|---|---|---|
| **A — Pull request only** | A merge asks GitHub for one Mac, the package job's. The Probe's Windows and Android heads still run on main. | Main no longer shows its own Apple build. The pull request's green check is the proof. |
| **B — Keep both** | As now: three Macs per merge. The new retry workflow starts a Probe Apple build again when it got no machine. | Merges at busy hours are slower, and the Probe on main may sit red until a retry gets a Mac. |

**My recommendation: A** — the pull request already built the same code on the same Mac image, and fewer Macs per merge means the package job gets one sooner.

### 2. Which video editing steps should the package offer?

Each step runs through the FFmpeg program already on the machine (the package needs it today to write its MP4). Finding FFmpeg moves out of the video engine's part, so editing works even where that engine does not. The steps: cut a part out; join clips; lay a voice or music over a clip; take the sound off; change size or shape; change speed; save frames as pictures; burn subtitles in, after a check that the installed FFmpeg has its subtitle part.

| Option | What happens | What it costs |
|---|---|---|
| **A — All eight** | Every step above is built, one row each. | The most build time; the subtitle step stops with a clear message where FFmpeg cannot do it. |
| **B — Only the ones you list** | Only the steps you name are built. | Less work now; the rest wait. |

**My recommendation: A** — each step is one FFmpeg command behind one interface, so all eight cost little more than four.

### 3. Should a second family of video model come next?

A third implementation would make video through the picture engine the package already carries, whose video call is unused today. The first model would be the small Wan text-to-video model: a short silent clip at 480p. Before anything downloads you would see the exact files with their total size, the free space, the memory at which the run stops itself and a time limit, and the download starts only on your yes.

| Option | What happens | What it costs |
|---|---|---|
| **A — Yes, after editing** | Wan is added once the editing steps are built. | One more download, which you approve first. |
| **B — Not now** | It stays in the roadmap. | Only the present engine makes video. |

**My recommendation: A** — it proves a new video model is added without changing the interface.

### 4. How should the sound after the last word be dealt with in the scene of 24 December? *(added 2026-12-25; corrected and trial added 2026-12-26)*

Every clip of that scene says all six Hindi words, timed; after them the sound check reports "tone or music" from about 3.1 seconds. That sound is already there before FFmpeg writes the file, so it comes from generation. What was measured does not say which part of generation, and it does not single out the wording or the seed. *(The first version of this page said more than that.)*

**The trial of 26 December**, on a separate copy that was not graded: the same scene with only "No music, no other voice" taken out, same seed, pictures and voice. The tone or music was gone, but the words failed: an extra "तीन" was heard at 1.3 to 2.0 seconds, and the first two words could not be settled. The saved scene was not changed.

| Option | What happens | What it costs |
|---|---|---|
| **A — Keep the saved scene** | The three clip checks stay failed until something else changes. | Nothing now. |
| **B — Save the shorter direction anyway** | The trial direction is saved and the three proofs run again; they fail on the words unless the next renders differ. | About 50 minutes, likely failed. |
| **C — Change the requirement** | Quiet sound after the words, below a level you set, no longer fails a clip. | An amendment. Today's sound is about −41 dB on average, −36 dB at its loudest. |

**My recommendation: A** — the trial removed the sound but broke the words, so neither direction passes today. The trial clip is beside the original in the 25 December run folder for you to hear.

### 5. Should a picture request take kept pictures to follow? *(added 2026-12-26, from TrStudio)*

TrStudio wants the same face and clothes in every scene. Today a picture is made from a line of text only. The picture engine the package carries can already start from a picture with a strength, and can take reference pictures, but neither is passed through, and the small picture model used today does not follow references.

| Option | What happens | What it costs |
|---|---|---|
| **A — Yes, with a model that follows references** | A request takes pictures in order and a strength, and a model that supports it is added; nothing downloads before you approve its files and size. | A build and a download you approve. |
| **B — Starting picture only** | One starting picture and a strength on today's model. | Less work; the face can still drift. |
| **C — Not now** | Text only, as today. | TrStudio keeps getting a new face each time. |

**My recommendation: A** — only a model that follows references gives TrStudio the same face; B alone would not.

### 6. Should the package run picture models that come in separate files? *(added 2026-12-26, from TrStudio)*

TrStudio uses FLUX.2 klein on this Mac. It comes as three files (the picture model, a text reader and a picture decoder). The package hands the engine one file only, although the engine has a place for each part. No file list on this machine gives the sizes, so none is quoted.

| Option | What happens | What it costs |
|---|---|---|
| **A — Yes, FLUX.2 klein first** | A model made of several files can be named, starting with FLUX.2 klein; its files and size are listed for your yes before any download. | A build and a download you approve. |
| **B — Not now** | Only one-file picture models. | TrStudio stays on its own setup for these pictures. |

**My recommendation: A** — the engine already supports it; the gap is on the package's side.

### 7. Should a silent shot move from a first picture to a last picture? *(added 2026-12-26, from TrStudio)*

The talking model on this Mac shares its readers and decoders with a second form that moves from an exact first picture to an exact last one, but that form's main model file was never downloaded. No file list here gives its size, so none is quoted. This is the same engine, not the second family of model in decision 3.

| Option | What happens | What it costs |
|---|---|---|
| **A — Yes** | A clip request can name the first and last picture and ask for no sound; the missing file is listed with its size for your yes first. | A large download you approve, and a build. |
| **B — Not now** | Talking clips only. | TrStudio cannot make silent linking shots this way. |

**My recommendation: A**, after decision 4 is settled — the shared files are already here.

### 8. Should each call carry the provider's balance, and be refused when the balance cannot pay? *(added 2026-12-26, from TrStudio)*

Today a call's record has its tokens and an estimated price. TrStudio asks for the balance just before and after the call, the moment it was sent and answered, and a plain refusal before sending when the balance is short. Providers that give no balance would say so, never zero. Tonight I fixed one fault on the price that is already promised; this part is new.

| Option | What happens | What it costs |
|---|---|---|
| **A — All of it** | Balance before and after, times, and the refusal, for every provider that tells its balance. | The most work; each provider's balance call is different. |
| **B — Times only** | Sent and answered moments on every call. | Small; no balance. |
| **C — Not now** | As today. | A short balance still shows only as the provider's error. |

**My recommendation: A** — a refusal before sending is what saves the money.

### 9. Should the package say which model files are in place, and how should small files be checked? *(added 2026-12-26, from TrStudio)*

TrStudio wants to show "installed" or the size still to download before any download starts. That is a new call; the sizes come from the model site, so it needs the network but downloads nothing. While checking, I found that the model site gives a fingerprint only for its large files, so small files are checked by size alone, although the written rule says every file is checked by both.

| Option | What happens | What it costs |
|---|---|---|
| **A — New call, and small files checked by the site's own short fingerprint** | Each file with its size and an in-place flag; small files are checked by the fingerprint the site does give. The written rule is changed to match. | A build and a change to the rule. |
| **B — New call only** | The rule is changed to say small files are checked by size. | Small. |
| **C — Not now** | As today. | A screen cannot say "installed" before the button. |

**My recommendation: A** — every file gets a real check.

*29 December 2026:* the file query that A and B share was built (BRD-291). It reports presence by size and never calls a file verified. How small files are checked is still yours to choose.

### 10. How many reference files may a talking clip take? *(added 2026-12-26)* — **answered A on 26 December 2026**

**Your answer: A — twelve.** The written rule now says at most 9 pictures, at most 3 voices and at most 12 reference files in all (BRD-247, REQ-RAG-190, the Architecture page). The engine is unchanged.

The written rule says 16 files together. The engine itself refuses more than 12 (9 pictures and 3 voices), and only its outer wrapper allows 16. Tonight the package keeps 9, 3 and 12.

| Option | What happens | What it costs |
|---|---|---|
| **A — Twelve** | The written rule is changed to 9 pictures, 3 voices, 12 in all, as the engine runs. | One amendment; no code. |
| **B — Sixteen** | The engine is changed to take 16. | A change to carried code the model was not made for; no promise it works. |

**My recommendation: A** — 16 cannot run in this engine today.

### 11. Which number does the next release carry? *(added 2026-12-26)*

Seven project files carry a version one minor step above the last release tag (v1.2.3), and seven places in the documents name that same number ("since …", "for …"). The packages split out under that heading already shipped under 1.2 tags. This page does not repeat the number, because the document check refuses any number above the last tag. I changed none of them: the old reports and package names stay as written.

| Option | What happens | What it costs |
|---|---|---|
| **A — The next tag is the files' number** | Nothing changes now; the check passes once you tag it. | The documents' "since …" stays wrong for the split packages, which shipped earlier. |
| **B — You name the number** | I write "new in the next release" where a number is guessed and set the project files to your number. | One short pass. |

**My recommendation: A** — fewest changes, and the check clears with the tag.

### 12. What happens to the probe's preferences file in your Library? *(added 2026-12-26, repair job 1)*

macOS wrote `~/Library/Preferences/com.techierathore.techierag.probe.plist` when the probe was launched (last on 26 December). The framework's end check asks for it to be removed and keeps asking. You told me not to remove it and not to take it off the check's list, so I did neither.

| Option | What happens | What it costs |
|---|---|---|
| **A — You remove it yourself** | You delete the file; I then run `tf-resources.sh forget outside` for it, and the check stops asking. | One minute of your time. |
| **B — Keep it and keep it on the list** | Nothing changes; every run ends with this same question until the later job proves where macOS writes it. | The question repeats. |

**My recommendation: A** — the file holds only window settings, and the later simulator job will show whether a launch writes it again.

### 13. Where should an offline test launch of the probe find its model? *(added 2026-12-26, repair job 1)*

A test launch now gets a new, empty folder for everything it writes, the model folder included, and stays offline. So the embed button always stops and names the missing model files, unless downloading is allowed.

| Option | What happens | What it costs |
|---|---|---|
| **A — A read-only model folder you name** | A test launch reads the model from a kept folder (for example under `.verify/models`) and writes nothing there. | A requirement amendment, then a small build. |
| **B — Copy the model in per launch** | The launch script copies the model files into the new folder first. | 2.3 GB copied per Mac launch. |
| **C — Leave it** | Offline launches only prove the refusal; real presses allow the download explicitly. | No real offline press. |

**My recommendation: A** — no copy, no download, and the launch still writes only to its own folder.

### 14. Two apps in one PostgreSQL database: who puts pgvector there? *(added 2026-12-30, found while repairing the Live PostgreSQL check)*

PostgreSQL holds the pgvector extension once per database, in one schema. `PgVectorStore` creates it when it is missing, and it then lands in the first schema of the connection's search path. I tried two apps, each with a schema of its own, in one new database on PostgreSQL 18.6 with pgvector 0.8.6:

- The first app starts. The second one stops with `type "vector" does not exist`.
- When the first app's schema is dropped with `CASCADE`, the extension goes with it, and so does the vector column in the second app's own table.
- With the extension in `public`, both apps start and store.

An app that has the database to itself is not touched by this, and neither is one where pgvector was installed in `public` beforehand. I changed nothing in the product.

| Option | What happens | What it costs |
|---|---|---|
| **A — The store asks for `public`** | A missing extension is created in `public`, whatever schema the app uses. An extension that is already there stays where it is. | A requirement amendment, one line in the store, a live test. A connection without `public` in its search path has to name it. |
| **B — Say it in the guide** | The UsageGuide tells hosts with several schemas to install pgvector in `public` first. The code stays. | A short text. Who does not read it can still lose a column. |
| **C — Leave it** | Nothing changes. | The fault stays for apps that share a database. |

**My recommendation: A** — the second case loses data, and nobody expects dropping one app's schema to do that.

## What I do when you answer

- A: in `probe.yml`, the iOS and Mac Catalyst jobs skip a push to main. The report counts them as "not run (pull request only)", not failed. I update the probe tests and the Probe section of the DevGuide, then run the tests. About 20 minutes.
- B: nothing changes. I note the choice in DECISIONS.md.

- Decisions 2 and 3: I run the amendment again to turn your answer into requirements and checklist rows; nothing is built before that. About 30 minutes.
- Decision 4: the trial came first, on a separate copy that is not graded (done 26 December). The saved scene changes only after you have listened and chosen B; then the three proofs and the verifier run. A changes nothing. C, I run the amendment first.
- Decisions 5 to 9: the amendment first, then the build; any download waits for your yes on its listed files and size.
- Decision 11: A, nothing; B, one pass over the fourteen places.
- Decision 12: A, I run `tf-resources.sh forget outside` once you say the file is gone; B, nothing.
- Decision 13: A or B, the amendment first, then the build and the test; C, nothing.
- Decision 14: A, the amendment first, then the store and a live test with two schemas; B, the text in the UsageGuide; C, nothing.

## Copy this back to me

```
TechieRag: decision 1 — go with option A. The Probe's iOS and Mac Catalyst heads run on pull requests only, not on a push to main; the report says "not run (pull request only)" for them on main.
```

```
TechieRag: decision 1 — go with option B. Keep the Probe's Apple heads on a push to main; note it in DECISIONS.md.
```

```
TechieRag: decision 2 — go with option A, all eight editing steps.
```

```
TechieRag: decision 2 — go with option B, only these editing steps: <list>.
```

```
TechieRag: decision 3 — go with option A, Wan after editing, download only on my yes.
```

```
TechieRag: decision 3 — go with option B, not now.
```

```
TechieRag: decision 4 — go with option A, keep the saved scene; the three clip checks stay failed.
```

```
TechieRag: decision 4 — go with option B, save the shorter direction and run the three proofs again.
```

```
TechieRag: decision 4 — go with option C, quiet sound after the words below <level> dB does not fail a clip.
```

```
TechieRag: decision 5 — option <A, B or C>.
```

```
TechieRag: decision 6 — option <A or B>.
```

```
TechieRag: decision 7 — option <A or B>.
```

```
TechieRag: decision 8 — option <A, B or C>.
```

```
TechieRag: decision 9 — option <A, B or C>.
```

```
TechieRag: decision 11 — option A, or option B with the number <x.y.z>.
```

```
TechieRag: decision 12 — option <A or B>.
```

```
TechieRag: decision 13 — option <A, B or C>.
```

```
TechieRag: decision 14 — option <A, B or C>.
```
