# ProcSense: complete audit and improvement plan

_Written 30 November 2026 (UTC). Status: **second audit pass (30 Nov 2026), now including a real run of the app.** Every statement is marked VERIFIED (checked in git, code or a fetched page this session), CLAIMED (a document or aggregator says so, not checked) or PROPOSED (a plan, not built). Sections 9 and 10 list what was not done yet. Nothing in this file has been committed or pushed._

## 1. Executive summary

1. **`main` is not the latest work.** `origin/main` is at `f2cdb611` (16 Nov 2026) and equals the local checkout (0 ahead, 0 behind). All newer work by Moiz and Sannan sits on branches that are **not merged into `main`**. VERIFIED.
2. **One branch holds everything.** `origin/sannan47/p3-transport-polish` (`495616f5`, 26 Nov 2026) is a straight line of **125 commits** over `main`: 50 by Moiz (his `myt1x54/p3-complete` is an ancestor of it) and 75 by Sannan. A trial merge showed no conflicts. It changes 762 files (about +85,000 / -7,800 lines). VERIFIED.
3. **The "one giant menu" is the old state.** On this branch the player already has contextual per-character panels (patient, nurse, doctor, porter, anaesthetist, records, monitor, theatre team), a wrist menu, voice mode, a training board and a results card. These are built but have never been seen on a headset (CLAIMED complete; headset checks DC-13..15 are not run). Whoever judged the experience as one big menu was most likely looking at `main` or an older build.
4. **What is still weak is the world, not the menus.** Only 5 of 72 verbs have a physical object or emitter in a scene; the rest are reachable only through a panel or voice. Staff do not move through the hospital on their own schedule except the transport crew and the visiting nurse. Consequences are mostly states and text.
5. **Best free route for Gemma 4 31B:** keep the current route (Ollama Cloud, `gemma4:31b-cloud`) for the demonstration, add **Google AI Studio (`gemma-4-31b-it`)** as the primary API with **OpenRouter `google/gemma-4-31b-it:free`** as the fallback. Limits are disputed (section 5); neither can be called "reliable" without a measured test.

## 2. Repository recovery (VERIFIED)

| Item | Value |
|---|---|
| Local path | `C:\Users\RUHAN\Downloads\procsense-fyp-main\procsense-fyp-main` (the outer folder is not a repository) |
| Remote | `https://github.com/ruhank-dev/procsense-fyp.git` |
| Before | branch `main`, `f2cdb611`, clean except the untracked optimizer file |
| Now | local branch `audit/latest-team-work` at `495616f5` (created from the remote tip, no tracking) |
| Safety | `backup/main-before-audit-2026-11-30` points at the old `main`; nothing was reset, merged into `main`, committed or pushed; 3 older stashes untouched |
| Working tree | clean apart from this file, the prompt-history entry and one `.gitignore` line (a local notes file), all uncommitted |

Other remote branches: `sannan47/p3-{character-reactions, equipment-motion, patient-profiles, patient-reactions, theatre-handover}` (all ancestors of the tip, intermediate steps), `fix/quest-visual-quality-regression` and `quest-perf/*` (ruhank-dev), dependabot branches. Decision needed from the owner: fast-forward `main` to the tip, or merge by object per the Unity-aware merge rule. Not done.

### Who changed what (from commit messages; file-level review pending)
- **Moiz (50 commits, to 16 Nov):** contextual panels and selection (`Interactable`, binder, `ContextPanel`, wrist menu), voice addressee, results card and transition, training tests, laptop connection status and discovery beacon, golden playthroughs through the app's `ActionGateway`, generated cases in training, release candidate `p3-rc1` (APK and checksum).
- **Sannan (75 commits, 17 to 26 Nov):** Rocketbox staff for transport (porter, nurse, doctor, patient), staff head-turn and lip-sync, doctor in the bay, patient profiles by sex and age, patient flinch / nod / arm offer / signing / sit-up with a rising bed back, BP cuff swelling, oxygen masks and flowmeter, finished trolley, wheelchair and cylinder, IV cannula placed by hand, sharps bin, raise bed head, comfort settings and vignette, sounds (door, curtain, ECG), menu-room dressing.
- Task index on the tip: **220 tasks: 130 Done, 44 In progress, 46 Planned** (`docs/plans/p3/p3-task-index.md`, CLAIMED; generated from plan files, not from tests I ran).

## 3. Implementation audit (partial)

### 3.1 Architecture (VERIFIED from docs and file tree)
Deterministic C# engine (`src/ProcSense.Core`) decides state and score; FastAPI backend with PostgreSQL verifies sessions by replay and hosts the AI gateway; Unity 6 / URP client for Quest 2/3. Unity scripts: UI 44 files, Views 76, Voice 18, Interaction 16, Flow 8, Records 9, others (about 25,000 lines in total). Scenes: Boot, MainMenu, PatientBay, Corridor, OT, Recovery and review scenes.

### 3.2 What the player can do on the tip
| Area | Finding | Evidence |
|---|---|---|
| Contextual character menus | Exist and are bound at runtime by object name (`Interactable.Mark` for "Rocketbox patient*", "Nurse*", "Doctor*", "Porter*", the theatre pair, monitor, records). Not placed in scenes, which is why a scene scan finds no references. | `unity/Assets/Scripts/Interaction/InteractableBinder.cs` (Rules table), `Flow/MenuFlowInstaller.cs:56`, `Interaction/ContextPanel.cs` (`Toggle`) |
| Catalogue | 72 engine verbs, each with a catalogue entry and a reachable entity or the wrist menu; generated from `content/ui/tablet.json` into `content/ui/interactions.json` | `docs/plans/p3/interaction-matrix.md` (generated) |
| Physical interaction | Only **5** verbs have scene emitters (attach_sensor, measure_nibp, measure_temperature, open_notes, read_wristband) | same matrix |
| Voice | Only **13** verbs are spoken by the catalogue, plus the Gemma spoken-order path | same matrix; `Voice/SpokenActionRouter.cs` |
| Characters | Procedural patient (breathing, blink, mood face and pose, guarding, flinch, nod, sign, sit-up); staff presenters (head turn, mouth); transport crew walk and push the trolley; visiting nurse (`NurseVisitActor`) | `docs/plans/p3/animation-inventory.md` |
| Gaps stated by the team | Nurse "write on clipboard / hand item", doctor "point / nod / shake head", receptionist actions, hand-over of items; skin signs not reported by Core; nothing sets the patient's look-at target | animation inventory sections 2-4 |
| Headset evidence | None. Quest frame rate unmeasured (DC-13); panel placement, microphone and comfort unverified (DC-08/11/14/15) | `docs/context/ProcSense_Current_State.md` section 7 |

### 3.3 Scope check against the pre-operative preparation brief
The engine and content cover S1 (planned gallbladder removal) and S2 (emergency appendix removal) from admission to WHO Time Out, with 63 playable cases (CLAIMED). Whether the *player-facing* flow covers receptionist handover, medication verification and equipment readiness end to end was **not tested** this pass.

### 3.4 Audit coverage
The live run, the verb sweep, the test results and the engaging-versus-existing judgement are in sections 13 and 14. Still not audited: backend code and tests, build settings and the Android build, a scene-by-scene prefab review, duplicate or dead assets (only totals were taken: Textures 1.1 GB, Models 324 MB, Characters 164 MB, 151 prefabs, 466 materials, no TODO or FIXME markers in the Unity scripts).

## 4. Why the experience feels lifeless (analysis; the cause list is VERIFIED only where cited)

| Cause | Why it produces the "quiz" feel | Evidence |
|---|---|---|
| The original surface is a tablet with the whole catalogue | One screen holds every action, so the player scans a list rather than decides whom to approach | `content/ui/interactions.json` is generated *from* `tablet.json`; contextual panels are a later layer on the same catalogue |
| Panels still list verbs | A nurse panel is a shorter list, still a menu of correct answers | `ContextPanel` renders catalogue rows per entity |
| Feedback is a state change, not a story | Success and refusal are shown as text or ticks; few consequences play out in the room | 5/72 physical emitters; animation gaps |
| The world is mostly static | Staff stand at posts; only transport and the visiting nurse move | animation inventory section 4 |
| The reason for an action is not surfaced as a cause | The training board shows the objective and how-to; the *why* is in debrief text | `UI/Training/TrainingBoardView.cs`, plan p3-06 |

This is an analysis of design, not a user study. It should be confirmed by watching one real session (section 9, video).

## 5. Gemma 4 31B provider research (checked 30 Nov 2026)

Exact model: **Gemma 4 31B IT**, released 2 Apr 2026 (OpenRouter listing). Id differs by provider: `gemma-4-31b-it` (Google AI Studio), `google/gemma-4-31b-it:free` (OpenRouter), `google/gemma-4-31b-it` (NVIDIA), `gemma4:31b-cloud` (Ollama Cloud).

| Provider | Exact model | Free usage | RPM | RPD | TPM | Card | API | Verified status |
|---|---|---|---|---|---|---|---|---|
| Google AI Studio | gemma-4-31b-it | Free of charge, "Not available" paid tier (summary of pricing page, not verbatim) | forum: 30 | forum: 14,400 (was 1,500) | forum: 16,000 (was unlimited) | not stated | Gemini API; OpenAI-compatible endpoint exists | **Official docs give no Gemma numbers.** Figures come from user posts on Google's forum from 14-17 Jul 2026 (Google replied only "looking into it"). Aggregators disagree (15 RPM / 1,000 RPD vs 30 / 14.4K). Current values must be read in the AI Studio dashboard. |
| OpenRouter | google/gemma-4-31b-it:free | free variant, served by Google AI Studio only | 20 | 50, or 1,000 after buying 10 credits | not stated | no for free use; purchase raises the daily cap | OpenAI-compatible; tools supported per listing | **VERIFIED on the official limits page.** |
| NVIDIA NIM | google/gemma-4-31b-it | trial endpoint under the API Trial Terms | not stated on official pages (an aggregator says about 40) | not stated | not stated | not stated | OpenAI-compatible `integrate.api.nvidia.com/v1` | Official pages give no limit; trial terms not read; needs an NVIDIA account and key. |
| Ollama Cloud | gemma4:31b-cloud | the project's current route; pricing page shows "Pay as you go, $0" with 3 concurrent requests and no stated free quota | not stated | not stated | not stated | not stated | local Ollama relay | Free-plan quota for this tag is **not stated** on the pages read; the project relies on it today (ADR-0024). |
| Hugging Face, Groq, Together, Fireworks | not searched | - | - | - | - | - | - | **Not researched yet.** Do not assume Gemma 4 31B is there. |

**Ranking (provisional, no latency or reliability measured):**
1. Primary: **Google AI Studio.** Same model family as the existing Gemini work, highest published-by-users capacity, direct API.
2. Fallback: **OpenRouter free variant.** Only verified limits (20 RPM, 50/day is thin for a demo; 1,000/day if the owner chooses to buy the 10-credit top-up, which needs explicit approval and is not done).
3. Keep Ollama Cloud as the current default until a measured comparison exists.
Third-party warning: one aggregator test reported 1 of 16 free requests succeeding on the free 31B route. That is a single unverified report; run our own 100-request test before relying on any provider.

## 6. Existing AI workflow, and the requested change (PROPOSED)

- The project's runtime AI (VERIFIED in `ProcSense_Current_State.md`): Gemma 4 31B cloud for speech and order interpretation and dialogue, local Qwen3.5 4B for plan composer, debrief and fallback, offline grammar as the last fallback, deterministic engine always deciding. **None of this depends on the exhausted subscription** and none of it should change.
- The exhausted subscription was used for the **visual QA review loop** (a strict image-review round for scene screenshots, `unity/Tools/QA`, `docs/qa/visual_qa_register.*`). Replacing that reviewer with Gemini (image input, free AI Studio tier) is a tooling change only. It needs an API key that **the owner must create and store in the git-ignored `.env`**; no key was requested or used. Privacy note: screenshots would leave the machine, so the per-provider authorisation rule in the creative-system policy applies.
- Keep: change-aware testing, content-hash caches, the cloud-routing gates and consent rules, one cloud request at a time, local fallbacks, the frozen speech evaluator.
- Not changed this pass: no code, config or workflow file.

## 7. Proposed experience (PROPOSED; to be reviewed before any build)

Principle: reuse what exists (`Interactable`, `ContextPanel`, `CharacterPresenter`, `NurseVisitActor`, `TransportActor`, the training board, the engine's events) and change **how the player enters an interaction** and **what the room does in response**.

1. **Approach, then ask.** Panels open only when the player is within reach of or looking at a person. The nurse panel shows 3-5 intents grouped by her job (requests, documents, readiness), not verbs; the engine verb is chosen from the intent plus what the player said or picked.
2. **Dialogue with consequences.** Staff reply through the existing dialogue routes (Gemma with local fallback), in character; the engine's refusal is voiced by the person ("I can't give that until the allergy check is done") instead of a red cross.
3. **Events drive the room.** A small director fires scheduled events from engine state (nurse arrives with the chart, porter arrives, monitor alarm, relative asks a question). It uses the existing visiting-nurse and transport actors as the pattern.
4. **Physical where it teaches.** Promote the next verbs from panel-only to hand actions, in this order: read chart (`open_notes`, exists), check allergy band, confirm fasting status (patient plus chart), hand over consent form, oxygen and IV set-up (already partly built).
5. **Consequences visible.** Skipped checks show up as a changed patient state or an escalated question from staff, using engine-reported state only (no invented clinical rules; clinical content stays under the existing source-register and review process).
6. **Why, not which.** The training board keeps the objective and shows the engine's reason id for a refusal in plain words; the debrief replays three decision points with the reason.

Needed assets are mostly in the project (Rocketbox, Quaternius clips, sounds). Gaps listed by the team (clipboard writing, nod, point, hand item) are the main animation work; procedural head and arm gestures are already the chosen approach.

## 8. Roadmap (PROPOSED, to be confirmed after review)

| Priority | Task | Status now | Effort | Acceptance |
|---|---|---|---|---|
| P0 | Merge the team branch into `main` (owner's merge decision), run change-aware checks, build and record the current build | not started | 1-2 days with Unity lock | `main` contains the 125 commits; checks green; build launches |
| P0 | Headset checks DC-08/11/13/14/15 (Sannan) | not run | 1 day | evidence files in `docs/testing/results/` |
| P0 | Watch one full session (video) and confirm the problem list in section 4 | not done | 0.5 day | recorded video, notes |
| P1 | Proximity-gated panels and intent-based staff menus | partly (`Interactable`, `ContextPanel`) | 3-5 days | a panel shows only for the addressed person; menu-only walkthrough still passes |
| P1 | Event director for staff arrivals and alarms | patterns exist | 4-6 days | 3 scripted events in S1 and S2, deterministic and replay-safe |
| P1 | Gemini image reviewer replacing the exhausted review loop | not started | 1 day plus owner key | review round runs on one screenshot |
| P2 | Close animation gaps (nod, point, write, hand item) | open in animation inventory | 1-2 weeks | each clip reviewed by the owner |
| P2 | Provider benchmark (100 requests per provider, latency and error rate) | not started | 0.5 day | table with measured numbers |
| P3 | More physical emitters beyond 5/72 | - | open-ended | matrix column grows |

Team split (suggestion, not a redesign): **Moiz** UI, flow, contextual menus and tests; **Sannan** characters, animation, equipment and headset checks; **Ruhan** engine, content, AI routing, event director and provider work. This follows the existing owners in the task index (Ruhan 84, Moiz 80, Sannan 46, Owner 9).

## 9. Still not done (honest list, updated after the live run)

- **No human or headset play-through.** The recording and the probes are scripted desktop runs of the real app. Nothing here says how it feels in a headset; Quest frame rate, comfort, microphone and panel placement stay unmeasured (DC-13..15, Sannan).
- **Not exercised in the recording:** voice (needs the laptop server and Ollama), the wrist menu, forms behind the doctor, anaesthetist and porter rows, the visiting nurse, the transport crew, patient reactions (flinch, nod, sit-up, signing), the debrief screen, S2 (appendectomy), examination mode.
- **Not run:** backend tests (PostgreSQL and Docker), Android build, the full headless CI (`task ci`).
- **Reddit:** no genuine thread was found (section 12); that gap remains.
- **Providers not searched:** Hugging Face, Groq, Together, Fireworks. No provider benchmark was run (it needs a key).
- **Docs upkeep:** `deferred-tasks.md` and the context files are not updated; only the prompt history, this file, the index row and `.gitignore` were touched.

## 10. Decisions and approvals needed

1. How to bring `main` up to date (fast-forward to `495616f5` or an object-level merge). Not done, per the owner's instruction.
2. Whether to create your own Google AI Studio key (section 12.3) for the Gemini reviewer and a provider benchmark.
3. Which of the proposals in section 15 to start first.
4. Whether to commit the demo video (6.8 MB) and this document; nothing has been committed.

## 11. Sources and access dates (30 Nov 2026)

- Google rate limits and pricing: https://aistudio.google.com/docs/rate-limits, https://aistudio.google.com/docs/pricing (no Gemma numbers on the rate-limit page; pricing page Gemma details from a summary)
- Google forum, 14-17 Jul 2026: https://discuss.ai.google.dev/t/gemma-token-limits-change/174816, https://discuss.ai.google.dev/t/accidental-change-intentional-or-maybe-someone-didnt-think-through-this-change-in-gemmas-configuration/174814, issue tracker 534781949
- OpenRouter limits: https://openrouter.ai/docs/api-reference/limits; model page https://openrouter.ai/google/gemma-4-31b-it:free
- NVIDIA: https://build.nvidia.com/google/gemma-4-31b-it
- Ollama: https://ollama.com/pricing, https://docs.ollama.com/cloud
- Aggregators (unverified, disagree with each other): freeinference.dev, freellmapi.co, free-llm.com, gemma4-ai.com
- Internal: `docs/context/ProcSense_Current_State.md`, `docs/plans/p3/*`, `unity/Assets/Scripts/Interaction/*`

## 12. Community, design and asset research (30 Nov 2026)

**Honest limit first.** Three targeted searches found **no genuine Reddit or forum thread** in which developers discuss why medical or training simulations feel like a quiz. None is cited and none is invented. A person should search r/vrdev, r/gamedev and r/unity by hand ("VR training boring", "serious game feels like a quiz"). Everything below is therefore **academic and vendor design advice plus official tool documentation**, not verified developer testimony.

### 12.1 What credible sources say about the quiz feel
| Claim | Source type | Source |
|---|---|---|
| VR emergency-medicine training: it is unclear which instructional-design features work best; pre-briefing and a facilitated debrief are recommended | systematic review (2026), abstract only | https://xr.jmir.org/2026/1/e84310/PDF |
| Experts, educators and technicians must be involved equally throughout a medical VR build | academic write-up | https://www.egms.de/en/journals/zma/2023-40/zma001598.shtml |
| Poor usability and missing interaction affordances are a common cause of low acceptance in clinical VR | thesis | https://eprints.bournemouth.ac.uk/39135/1/MATTHEWS%2C%20Thomas%20Joseph_M.Res._2023.pdf |
| An experience manager that drives NPC actions made a police training prototype more emotionally engaging than paper training | research paper (not read in full) | https://par.nsf.gov/biblio/10099541 |
| Choices should change outcomes, feedback should go beyond pass/fail, no two playthroughs identical | **vendor blogs, promotional** | https://trainingindustry.com/articles/learning-technologies/5-key-elements-to-make-vr-training-content-appealing/ |
| The scenario is only the concrete experience; the debrief supplies reflection, conceptualisation and experimentation (Kolb) | educator opinion (2015) | https://www.ncbi.nlm.nih.gov/pmc/articles/PMC4583830/ |
| VR in medical education: reviews and meta-analyses | systematic reviews | https://pubmed.ncbi.nlm.nih.gov/35136005/ , https://www.ncbi.nlm.nih.gov/pmc/articles/PMC6362387/ , https://www.ncbi.nlm.nih.gov/pmc/articles/PMC10001289/ |

Net: the redesign direction in section 7 (consequences, an event director, debrief) is consistent with this advice, but **no source isolates debrief or NPC-driven events as the cause of better learning in VR**. Treat section 7 as a hypothesis to test on our own build.

### 12.2 Tools (checked against official pages; versions and prices move, confirm before use)
| Tool | Free | Licence and catch | Fit |
|---|---|---|---|
| **Unity Behavior** (package) | yes | Unity states investment is reduced to bug fixes; v1.0.16 supports Unity 6000.0 to 6000.6; no Quest-specific performance report found | Optional for staff behaviour; a plain timed event director needs no package |
| **Ink + ink-unity-integration** | yes | MIT; supports Unity 2022.3 and above (Unity 6 not named); the compiler ships in builds unless moved to an editor-only assembly | Good for branching staff dialogue; our dialogue already runs through the Gemma routes with local fallback, so Ink would only suit fixed scripted lines |
| **Yarn Spinner** | free to ship | YSPL licence (credit required, no competing narrative tool, no AI-training use); the Unity plugin is paid (about 50 to 75 AUD, prices disagree) | Not recommended: paid and licence strings |
| **Dialogue System for Unity** (Pixel Crushers) | no | about 95 USD list; Unity 6 listed compatible | Not recommended: a paid tool duplicating what we have |
| **Quaternius Universal Animation Library 1 and 2** | Standard tier free | CC0; the pages do not list nod, point, write or hand-over clips, so **those clips are unverified** | Already in use (UAL1); check UAL2 clip names before assuming gaps are covered |
| **Mixamo** | yes (Adobe ID) | royalty-free for games, but raw files must not be redistributed; our project rule says Mixamo is not used unless the owner agrees; the Adobe FAQ page could not be fetched | Not now (owner rule); do not commit raw Mixamo FBX |
| **Microsoft Rocketbox** | yes | MIT; the repository also links a motion library of 417 animations | Already in use for people; the motion library is worth checking for gesture clips |
| **XR Hands 1.5.1** | yes | OpenXR only | Relevant to hand tracking, separate from the gesture gap |
| NavMesh patrol and scheduler samples on GitHub | yes | small community repos, not vetted | A timed event list plus NavMeshAgent between named station transforms is enough; keep agent count low on Quest |

### 12.3 Setting up a free Gemini API key yourself (official pages; nothing was created for you)
Source: https://aistudio.google.com/docs/api-key and https://aistudio.google.com/apikey (the old ai.google.dev addresses redirect there).
1. Open https://aistudio.google.com/apikey and sign in with your own Google account. Prefer a personal account: if "Create API key" is greyed out you lack permissions on an organisation project.
2. Accept the terms. A default project and key may be created for you; otherwise press **Create API key** and pick or create a project.
3. Do not paste the key into chat, code, documents or a screenshot. The project rule is `.env`: add one line `GEMINI_API_KEY=your-key` to the git-ignored `.env`, keep `.env.example` without the value, and load it through the backend's settings class (INSTRUCTIONS section 5). Never put the key in the Quest app: the headset must call the laptop server, which calls Google.
4. Keys made in AI Studio are authenticated keys by default from 28 May 2026, and unrestricted standard keys may be rejected; restrict the key to the Gemini API if asked.
5. Read your real limits for `gemma-4-31b-it` at https://aistudio.google.com/rate-limit (limits are per project, not per key; the daily count resets at midnight Pacific). The public docs do not state Gemma figures, so this page is the only reliable source.
6. Test with plain text: `POST https://generativelanguage.googleapis.com/v1beta/models/gemma-4-31b-it:generateContent` with header `x-goog-api-key` and body `{"contents":[{"parts":[{"text":"Hello"}]}]}`. An OpenAI-style endpoint exists at `https://generativelanguage.googleapis.com/v1beta/openai/`, but whether it accepts `gemma-4-31b-it` is **unverified**; list the models first. Image input for Gemma was documented only through the Files API upload; inline base64 is the usual Gemini route and must be tested.
7. **Privacy (official terms):** on the free (unpaid) service Google may use inputs and outputs to improve its products and human reviewers may read them, and it asks you not to submit sensitive, confidential or personal information. In the EEA, Switzerland and the UK the terms require paid services for API clients. Consequence for us: scene screenshots are acceptable; real patient data, real trainee data and unreleased clinical content are not. Card: the key page states no card requirement, but it does not say "no card" explicitly.
8. A 16K tokens-per-minute ceiling reported by users (July 2026, unconfirmed) would limit large prompts with images; keep review prompts small.

## 13. Live-run findings (measured 30 Nov 2026, desktop, Unity 6000.5.10f1, branch tip `495616f5`)

| Check | Result |
|---|---|
| Import and compile of the 762 changed files | exit 0, 0 compile errors |
| Unity EditMode, all | **560 / 560 passed** |
| Unity PlayMode, all | **373 passed, 1 failed, 22 skipped** (the skipped ones are explicit capture and benchmark tools, including the two audit probes of this pass) |
| The one failure | `EquipmentDropTests.Gravity_does_not_pull_attached_sensors_off_and_tablet_returns_settle_on_tray`: expected movement under 0.005, got 0.124. Not checked whether it also fails on `main`; may be real (equipment changes on the branch) or a physics-timing artefact |
| Engine unit tests (`dotnet test`) | 1,437 / 1,439 on the first run (two timing tests failed while Unity was using the CPU); those two suites then passed 30 / 30 when idle. A full re-run was not done |
| Backend, Android build, `task ci` | not run |
| Demo recording | 2,607 real frames; Unity then exited with an access-violation code (0xC0000005) after the test had passed. The sweep and the two full suites exited normally, so the crash is specific to this long rendering run and was not investigated |

### 13.1 Which of the 72 actions work in the running app
Method: every golden script in `tests/golden` was played through the app's own `ActionGateway` in a live `SimulationHost` (`AuditVerbSweep`, untracked). 214 of 222 scripts ran; 8 could not start in training mode (`STATUS_TOO_LOW`, the case is not approved for practice).

| Level of evidence | Verbs | Count |
|---|---|---|
| Accepted by the engine at least once through the gateway in a real run | all others | **58** |
| Never accepted in any run | detach_sensor, hold_medicine, interpret_imaging, interpret_result, offer_chaperone, report_mismatch, request_fluids, request_interpreter, request_iv_access, request_oxygen, request_wristband, say_concern, send_samples, tell_anaesthetist | **14** (12 appear in no golden at all; report_mismatch and request_wristband appear only in scripts that could not run in training, which is an inference) |
| Reachable from a panel row or the wrist menu (catalogue) | all 72 | 72 |
| Has a physical emitter in a scene or prefab (matrix of 15 Nov) | attach_sensor, measure_nibp, measure_temperature, open_notes, read_wristband | **5** (Sannan's later IV placement, bed-head and sharps-bin work may add emitters; the matrix was not regenerated, so this count is unverified for the tip) |
| Spoken by the catalogue | 13 verbs, plus the Gemma spoken-order path | 13 |

"Accepted" means the deterministic engine accepted it. It says nothing about whether a trainee would find the moment meaningful.

### 13.2 What the running panels showed (first page of each group only)
| Person or station | Groups | Rows listed | Available at the start of the case |
|---|---|---|---|
| Patient | 4 | 24 | 10 |
| Doctor | 1 | 6 | 6 (all open forms) |
| Monitor | 1 | 6 | 5 |
| Records | 1 | 6 | 5 |
| Porter / receptionist | 1 | 2 | 1 (the other is greyed: 'Identity not confirmed') |
| Anaesthetist | 1 | 5 | 4 |
| Theatre team | 1 | 6 | 6 |

- Seven rows were pressed in the recording and the engine accepted all of them; five greyed rows were pressed and each returned a plain-words reason (for example "Attach the blood-pressure cuff first", "Identity not confirmed").
- Interactables of the bay, corridor and theatre were all live at once from the first moment; no nurse existed among them.
- The theatre team's checks (anaesthetic machine, monitors) were accepted **at the start, from the bay, before the patient was identified, with no walk to the theatre.**
- After rows were pressed the panel's status text was empty in the log; other feedback (tick, sound, board) was not captured.
- The generic camera put the doctor's panel against a wall: a recording limitation, not an app finding.

### 13.3 What the 144 catalogue rows are made of
Counted from `content/ui/interactions.json` by verb: **57 (40%) are tick or check rows** (`checklist_item` 24, `tick_ward_item` 13, `check_station` 12, `prepare` 8), **34 are conversation** (ask, consent, summarise, teach-back and similar), **14 are hands-on-style** (attach, measure, examine, open notes, read wristband and similar), 39 are orders, results and handover. The theatre-team menu is 38 rows and the nurse menu 31, both mostly ticks. The grouping of verbs is my classification.

## 14. Exists is not the same as engaging (judgement from code, test results and the recording; no player was tested)

| Feature | Exists and runs | Engaging as it stands |
|---|---|---|
| Per-person panels | Yes, verified in the running app | Partly. Better than one tablet, but each is a list of rows. |
| Greyed rows with a reason in words | Yes, verified | Yes. The best teaching feature found: the room tells you what is missing. |
| Hands-on actions: attach SpO2 and cuff, thermometer, wristband, notes | Yes (5 verbs; scene emitters) | Most promising, but only 5 of 72 and untested on a headset. |
| Theatre and ward checklists (about 57 tick rows) | Yes, the engine accepts them | **No. This is the quiz feel.** Anywhere, any time, one press. |
| Doctor, anaesthetist, porter forms (orders, escalation, transport) | Yes, rows exist | Unknown: not exercised in the recording. |
| Staff head-turn, lip-sync, writing gestures | In code and tests | Unproven: not seen in the recording. |
| Patient flinch, nod, signing, sit-up | In code; the team's inventory says some are "not seen live" | Unproven. |
| Staff schedules and arrivals | Only the visiting nurse and the transport crew | **No event director.** Staff in view stood or sat still. |
| Consequences of mistakes | Engine score and refusals | Mostly numbers and text; no visible consequence in the room was observed. |
| Training board and hint | Yes | A text panel; board feedback was not captured. |
| Result | Yes (0 points, grade F after an immediate submit) | Works; the debrief screen was not shown. |
| Voice orders (Gemma) | Yes in code and tests | Not run in this pass. |

## 15. Recommended next steps (proposals; nothing here has been started)

Ordered by value against the deadline. Each keeps the deterministic engine in control (ADR-0005) and the existing menu path, so the menu-only golden playthroughs keep passing.

1. **Make "available" mean "sensible here and now".** Add a presence rule on top of the engine check: theatre checks only in the theatre, ward ticks only next to the nurse, patient questions only near the patient. Menu mode and voice mode can keep a bypass so the golden playthroughs and accessibility stay intact. Effort 3-5 days; Moiz (panels) with Ruhan (rule data). Acceptance: the recording repeated shows the theatre rows greyed in the bay with a reason such as "go to the theatre".
2. **Turn the biggest tick lists into short physical tasks.** Start with the six theatre station checks and the ward readiness items: walk to the station, look at or touch the object, then the check completes. Effort 1-2 weeks; Sannan (objects, animation) with Moiz. Acceptance: those rows no longer appear as a menu in the corridor.
3. **A nurse who is present and a small event director.** One nurse in the bay with 3-5 intents, plus timed events from a data file (arrival with the chart, alarm, porter arrives) that call the existing actors. Effort 4-6 days; Ruhan. Acceptance: three scripted events in S1 and S2, replay-safe.
4. **Prove the 14 untested verbs.** Add them to goldens or tests so "reachable" becomes "proven". Effort 1-2 days; Ruhan.
5. **Second recording** with forms filled, patient reactions triggered, voice on, the debrief and S2, to settle the "unproven" rows in section 14. Effort 1 day; reuse `AuditDemoCapture`.
6. **Investigate the one failing test and the Unity exit crash** and check both on `main`. Effort 0.5 day.
7. **Providers:** after you create the key (section 12.3), run a 100-request benchmark of Google AI Studio and OpenRouter and keep Ollama Cloud as the baseline. Effort 0.5 day.
8. **Headset session** (Sannan, DC-13..15) before judging comfort or frame rate.

## 16. Files of this pass
- Created: `docs/PROCSENSE_COMPLETE_AUDIT_AND_IMPROVEMENT_PLAN.md`, `docs/PROCSENSE_CURRENT_STATE_DEMO.mp4`.
- Modified: `.gitignore` (one line), `docs/index.md` (one row), `docs/previous_prompt.md` (entry 270).
- Untracked audit probes (not committed, Explicit only; delete or keep as you decide): `unity/Assets/Tests/PlayMode/AuditVerbSweep.cs`, `unity/Assets/Tests/PlayMode/AuditDemoCapture.cs`, plus Unity's `.meta` files for them.
- Outside the repository (D drive): frames, logs, `verb_sweep.json`, `panel_inventory.json` in `D:\ProcSenseWork\audit`.
