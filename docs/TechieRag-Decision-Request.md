# TechieRag — decisions I need from you

| | |
|---|---|
| App | TechieRag |
| Written | 2026-12-24 |
| Waiting on | 1 decision. Nothing has been changed for it yet; the CI fix itself is done and does not wait on this. |

## What happened

Your merge to main this evening (run 51622599539) published no package. GitHub had no free Mac for the job that builds TechieRag.Media, cancelled it after 15 minutes, and the publish job waited for it. That is fixed: the seven other packages now publish without the Mac, and a new workflow starts a Mac job again when GitHub gave it no machine.

One thing is left that is yours to choose. The same push to main also starts the Probe workflow, and its iOS and Mac Catalyst builds each want a macos-26 machine too. So every merge asks GitHub for three Macs at once, and tonight only one came. The same Probe builds already ran, green, on the pull request before you merged. Whether main should build them a second time is about what you want the main page to prove, so it is your call.

## What I need you to decide

### 1. Should a merge to main build the Probe's iOS and Mac Catalyst heads again?

The Probe's two Apple builds run on the pull request and again on the push to main. Running them only on the pull request leaves the one Mac a merge needs to the package job.

| Option | What happens | What it costs |
|---|---|---|
| **A — Pull request only** | A merge asks GitHub for one Mac, the package job's. The Probe's Windows and Android heads still run on main. | Main no longer shows its own Apple build. The pull request's green check is the proof. |
| **B — Keep both** | As now: three Macs per merge. The new retry workflow starts a Probe Apple build again when it got no machine. | Merges at busy hours are slower, and the Probe on main may sit red until a retry gets a Mac. |

**My recommendation: A** — the pull request already built the same code on the same Mac image, and fewer Macs per merge means the package job gets one sooner.

## What I do when you answer

- A: in `probe.yml`, the iOS and Mac Catalyst jobs skip a push to main. The report counts them as "not run (pull request only)", not failed. I update the probe tests and the Probe section of the DevGuide, then run the tests. About 20 minutes.
- B: nothing changes. I note the choice in DECISIONS.md.

## Copy this back to me

```
TechieRag: decision 1 — go with option A. The Probe's iOS and Mac Catalyst heads run on pull requests only, not on a push to main; the report says "not run (pull request only)" for them on main.
```

```
TechieRag: decision 1 — go with option B. Keep the Probe's Apple heads on a push to main; note it in DECISIONS.md.
```
