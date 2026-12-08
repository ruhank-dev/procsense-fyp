# Interactive simulation: who does what (08 Dec 2026 UTC)

For: Ruhan, Sannan, Moiz. Branch: `feature/interactive-simulation`.

## 1. What we are building

Four things, in both play modes (menus and voice):

1. **Every action is shown, not just applied.** Physical actions play a short equipment animation (needle, cannula, thermometer, mask, torch, and so on). Verbal actions (asking, explaining, consent, phoning) open a "cinematic" conversation scene with the character.
2. **Conversations are generated, varied and remember context.** The same question gets differently worded lines, and the AI dialogue keeps the last 12 turns.
3. **The next case is always ready.** After you sign in and after each case, the server builds your next case in the background. Each new case avoids the problems you have recently seen, so cases are genuinely different, not the same problems under new names.
4. **Voice works on the hosted server.** That server has no Whisper or Piper. Speech-to-text falls back to Gemini, using the same Google AI Studio key the voice already uses, and only with the person's cloud consent. Character speech falls back to the headset's own Android text-to-speech.

Rules that do not change:
- Voice needs sign-in. Signed-in users can still choose menus. Guests get menus only.
- Keep the existing UI.
- No secrets in code, logs or Git. No dropping or resetting database tables.

## 2. What is already done (on this branch)

Server (Python, `server/`):
- `models/prepared_case.py` and migration `0012_prepared_case.py`: a new table. The migration only adds; nothing existing changes.
- `repositories/prepared_cases.py`: add, take, waiting, recent and delete. Deleting a person also deletes their prepared cases.
- `generation/prefetch.py`: builds and stores the next case in the background. `generation/live.py` now avoids recently seen modules.
- `routers/scenario_packages.py`:
  - `/generate` hands over a prepared case if there is one, otherwise builds a case now.
  - New `POST /scenario-packages/prepare` returns 202.
- `asr/cloud.py`: Gemini speech-to-text fallback. `asr/service.py` and `routers/asr.py` use it.
- Config: `PREPARE_AHEAD` (0 to 3, default 1) and `GOOGLE_ASR_MODEL`. Both are explained in `server/.env.example`.
- Tests: `tests/test_asr_cloud.py` and a new test in `tests/test_sessions_api.py`. The **full server suite passes locally: 594 passed, 0 failed.**

Unity (`unity/Assets/Scripts/`):
- `Performance/` (new):
  - `ActionPerformer` plays the animations.
  - `ConversationScene` runs the conversation scene: letterbox bars, a transcript, and the choice buttons in menu mode.
  - `Cinematic` draws the bars, the decision card and the captions.
  - `PerformanceTable` maps each verb to an animation.
  - `Phrasebook` holds varied wordings.
  - `PropLibrary` (plus `Resources/Performance/PropLibrary.asset`) supplies the equipment models.
- `Voice/DeviceSpeech.cs` (new): Android text-to-speech.
- Edited files:
  - `TeamConversation`, `VoicePlayer`: dynamic replies.
  - `InteractionMode`, `SettingsPanel`, `MenuFlowInstaller`: the voice gate and warming up the next case after sign-in.
  - `PackageClient`: the `Prepare` call.
- Tests: `Tests/EditMode/PerformanceTests.cs`, `Tests/PlayMode/PerformanceSceneTests.cs` and `TestDefaults.cs`.

**Verified on 08 Dec 2026 UTC (local runs, not CI):** the Unity project compiles. All 612 EditMode tests pass, including the 4 new `PerformanceTests`. The 10 PlayMode tests for the new scenes, the context panel, the interaction mode and the settings panel pass. Not yet run: the full PlayMode suite. Nothing has been tried on the Quest.

## 3. Who does what

Each person: create your own branch from `feature/interactive-simulation`, for example `feat/sannan-voice-fallbacks`, and open a pull request back into `feature/interactive-simulation`. Not into `main`.

### Ruhan: Unity build health, hosted setup, merging
1. Done: compile fixed (a corrupted `DeviceSpeech.cs.meta`), and the EditMode suite and the new PlayMode tests pass.
2. Run the full PlayMode suite once on an idle machine.
3. On Render, set the environment variables in section 5, including a free Google AI Studio key.
4. Check how each animation looks in the Editor. Write a short ADR or change report for this feature.
5. Review and merge the team's PRs into the feature branch. When CI is green, merge the feature branch into `main`.

### Sannan: voice, on the hosted server and on the Quest (DT-328)
You built the voice, so this part is yours.
1. Run the server locally **without** faster-whisper, with `CLOUD_PROVIDERS=google` and a Google key in your own `server/.env` (never committed). Check that `/asr` transcribes a WAV through `asr/cloud.py`. Then check it is refused when the person has not given cloud consent.
2. On the Quest, check that character lines are spoken by `DeviceSpeech` when the server sends no audio. Check the pitch per role, that a new line interrupts the old one, and that subtitles still show.
3. Voice mode inside `ConversationScene`:
   - Speaking to a character should open the scene even when it was not opened from a menu.
   - Spoken turns should appear in the transcript.
   - "Show choices instead" should switch to menu choices.
4. `VoicePlayer.Rephrase` and `TeamConversation`: check that generated replies do not repeat, stay on topic, and fall back to the authored line when the AI is unavailable. Check latency on the hosted server.
5. Voice gate: as a guest, selecting voice should open sign-in. After sign-in, voice should work. Signing out should fall back to menus.

### Moiz: server, database and panels (DT-327)
You built the server, accounts and the context panels, so this part is yours.
1. Review migration `0012_prepared_case` (row-level security on, anon and authenticated revoked, the same pattern as 0010). Check it is safe on the hosted database: it only adds a table and must not touch existing data.
2. `generation/prefetch.py`:
   - Check concurrency: two requests at once must not hand over the same prepared case (`take` uses `skip_locked`).
   - Check that a failed background build is logged and does not block the next one.
   - Check that cases do not pile up beyond `PREPARE_AHEAD`.
3. Timing on the hosted service (free instance): how long does the background build take? Is the second case really instant? Write the numbers into DT-327 in `docs/deferred-tasks.md`.
4. Privacy: check that deleting or exporting a person's data covers `prepared_case`, and that nothing personal is stored in it.
5. `ConversationScene` and `ContextPanel` (Unity):
   - Clicking a character should still list its options.
   - The choice buttons should act exactly like the panel's buttons (`ContextButtonEmitter`).
   - The scene closes when you walk away (more than 4 m), after 40 s of no activity, or when a new session starts.
   - Exam mode should show no practice hints.
   - The panel is rebuilt on every new line. Make it update the transcript only, to save frame time on the Quest.

## 4. Known open points (anyone may take one, but tell the others first)
- DT-329: four slow PlayMode transport tests (a time limit on a busy machine).
- DT-330: the animations and the conversation scene have not been checked on the headset.
- The asset manifest and pipeline-JSON checks may complain about the new files under `Resources/Performance/`. Fix this if CI says so.

## 5. Hosted settings (Ruhan sets these on Render; never put values in Git)
`LIVE_GENERATION=true`, `CLOUD_ROUTING_ENABLED=1`, `CLOUD_TRAINEE_DATA_APPROVED=1` (owner's decision), `CLOUD_PROVIDERS=google`, `GOOGLE_AI_API_KEY` (free key from aistudio.google.com/apikey), `GOOGLE_LIVE_MODEL=gemini-3.5-flash-lite`, `GOOGLE_MODEL=gemma-4-31b-it`, `CLOUD_CONCURRENCY=3`, and optionally `PREPARE_AHEAD=1`. Users must tick cloud consent in their settings for voice to work on the hosted server.

## 6. Rules
- Do not push to, merge or delete the `experimental` branch. It is Ruhan's backup and only he may change it.
- No secrets in code, logs, screenshots or Git. Use `server/.env`, which is git-ignored, or Render's settings.
- Do not drop or reset database tables, delete users, or copy test users into the hosted database.
- No force-push and no `--no-verify`. Pushes to `main` run the full local CI (`.githooks/pre-push`).
- Run `task ci`, or at least the tests for what you changed, before asking for a merge.

## 7. Update 09 Dec 2026 UTC
- Animations now target the patient that is drawn (the Rocketbox body, found by its Bip01 bone names), not the hidden stand-in; props rest on the measured skin. Checked frame by frame in the Editor (`PerformanceFrames`, run with `--frames-dir performance`).
- Real cloud voice check from the laptop with the Gemini key: Gemini speech-to-text transcribed a spoken question word for word (3.4 s); Gemini Flash-Lite answered in the patient's role, differently worded each time (1 to 10 s). Not yet tried through the headset microphone.
- Trainee lines: about 7 wordings per conversation with the patient's name and greeting filled in (DT-332).
