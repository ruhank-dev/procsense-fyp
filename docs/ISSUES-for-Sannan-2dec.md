# Open issues for Sannan (2 Dec 2026)

This is from Moiz's Quest test of the menu-based mode on 2 Dec 2026.

The menu-based mode works end to end. Moiz finished a scenario on the headset with **89 / B**.

The branch for this handover is `myt1x54/scenario-testing`. Pull it and merge it into `main`.

Nothing below has been fixed yet. These are notes on what to work on.

---

## Reported on the headset

### 1. Voice mode does not work: it always says it did not hear you

**What happens:** Moiz holds push-to-talk and speaks. The headset then answers "I did not hear anything. Hold the button and speak." (or something close to it). Nothing gets recognised.

**Evidence: the request never reaches the laptop.** The server log covers the whole of Moiz's voice test. It shows:

- 423 requests in total.
- 211 `GET /health` and 211 `GET /ai/health`.
- 1 `POST /pairing/exchange` (200), so pairing worked.
- **No** `POST /asr/organisations/{id}/transcribe` and **no** `POST /speech/organisations/{id}/action` requests at all.

So the network, pairing and health checks are fine. The audio is thrown away on the headset before it is uploaded.

**Where it happens:** [PushToTalk.cs:115](../unity/Assets/Scripts/Voice/PushToTalk.cs). On release, `WavEncoder.HasSpeech(samples, _rate)` returns false, so the clip is never sent.

[WavEncoder.cs:53](../unity/Assets/Scripts/Voice/WavEncoder.cs) returns false in either of these cases:

- fewer than 0.25 s of samples came back, or
- no sample has an absolute value above `0.01`.

**Likely causes, most likely first:**

1. **Microphone permission is never asked for at runtime.** No code calls `Permission.HasUserAuthorizedPermission` or `Permission.RequestUserPermission(Permission.Microphone)` (`UnityEngine.Android`). Without the grant, Quest hands Unity a mic that only records silence. That gives all-zero samples, which `HasSpeech` rejects. **Check first:** Quest Settings > Apps > ProcSense > Permissions > Microphone. If it is off, turn it on and test again. If voice then works, add a runtime permission request at startup or on the first press.
2. **Sample rate or device.** `UnityMicrophone.Begin` ([PushToTalk.cs:24](../unity/Assets/Scripts/Voice/PushToTalk.cs)) uses these settings:
   - always `Microphone.devices[0]`;
   - a fixed `WavEncoder.SampleRate`;
   - `loop = false`.

   Check `Microphone.GetDeviceCaps`. If the Quest mic does not support that rate, the clip can come back empty or silent.
3. **`GetPosition` at release.** `End()` reads `Microphone.GetPosition(_device)` and then calls `Microphone.End`. If the position is still 0, for example because the mic took time to start, `samples` is empty. Log `samples.Length` and the peak value before the `HasSpeech` check.
4. **Threshold.** If the mic is quiet on Quest, a peak of `0.01` may be too strict. Only change this after logging the real peak values.

**How to debug quickly:**

- Add a `Debug.Log` of the following just before the `HasSpeech` check: `Microphone.devices`, the sample rate, `samples.Length`, and the peak `|sample|`.
- Build, then run `adb logcat -s Unity` while you talk.

The server side is ready:

- [server/routers/asr.py:40](../server/routers/asr.py)
- [server/routers/speech_action.py:62](../server/routers/speech_action.py)

---

### 2. The patient monitor (BP / temperature / heart rate / SpO2) still does not show correct values

**What happens:** On the headset, the bedside monitor still does not show the right readings. The fix from the 1 Dec Quest test did not solve it.

**Where:** [EquipmentSurfaceView.cs](../unity/Assets/Scripts/Views/EquipmentSurfaceView.cs) builds the monitor text in `Render`. All values come from `state.Vitals` (the observable state):

- `spo2`
- `heart_rate`
- `systolic_bp` / `diastolic_bp`
- `temperature_c`

**Things to check:**

- **Which vitals are in `state.Vitals`.** They only appear once the right sensor is attached and accepted, and once it is measured for BP:
  - SpO2 probe → `spo2` and `heart_rate`;
  - cuff plus `measure_nibp` → BP;
  - thermometer → temperature.

  If a sensor attach from the menu is not accepted by the engine, that reading stays `--`. Compare the session log (`attach_sensor` entries, `Accepted`) with what the monitor shows.
- **BP can get stuck on "measuring...".**
  - At [EquipmentSurfaceView.cs:62](../unity/Assets/Scripts/Views/EquipmentSurfaceView.cs), `measuring` is true while `Patient.Physiological.Measured["systolic_bp"].AtStep < measureStep`.
  - If the engine never writes a new `Measured` entry for that measurement, the screen says "measuring..." forever.
  - Check this from the engine side in `ProcSense.Core`.
- **Refresh.** Check that the view re-renders when vitals change over time, not only when an action is taken. If it only re-renders on state events, heart rate and SpO2 can look frozen or stale as the patient gets worse.
- **Temperature appears in two places.** It is on the main monitor (`TEMP`) and on the separate thermometer surface (`Surface.Temperature`). Both read `temperature_c`. Make sure the right object in the scene uses the right `Surface` kind.
- **Units and format.** `value.Value` is shown as given, with no rounding. Check that the engine gives display-ready strings, for example `37.2`, not `37.2000001`.

**Ask Moiz for:** what exactly was wrong. Was it blank (`--`), stuck, the wrong number, or not updating? Which scenario was it? That says which of the checks above to start with.

---

## Other issues I've seen (not reported on the headset)

| # | Issue | Where / notes |
|---|-------|---------------|
| 3 | **PlayMode test `EquipmentDropTests` (gravity) fails.** It was already failing before this branch. The other PlayMode tests pass, and EditMode is 601/601. | `unity/Assets/Tests/PlayMode/` |
| 4 | **Stand screen next to the bed can block the hand ray.** In SC-31 the touch/stand screen sits between the trainee's hand and the patient, so pointing at the patient hits the screen. The automated run needed retries. A real user may find it awkward too. | Bed-side stand screen placement |
| 5 | **Batch runs and builds change `unity/Assets/XR/Settings/OpenXR Package Settings.asset`.** Restore it (`git checkout -- <file>`) before committing. Do not commit it by accident. | |
| 6 | **The pairing code changes every time the laptop server restarts.** After a restart, the headset must pair again. | `tools/setup/demo_laptop.py` |
| 7 | **Quest developer mode / USB debugging only works on the owner account.** The headset belongs to another account, so installing over adb only works when the owner's profile is active and "auto link" is on. | Deployment note |
| 8 | **Voice fallback model (`qwen3.5`, local) is not installed.** This is optional. Live voice uses Gemini Flash-Lite, because Gemma on Google is too slow for live replies. | Server AI config |
| 9 | **The GitHub repo is public.** Keep API keys only in the git-ignored `.env`. Never commit them. | |

## Changed on this branch (please review)

These fixes came from the scenario QA sweep:

- All 63 approved cases pass at A 100 in both training and exam, in the XR simulator.

The changes:

- **Training guidance answers urgent events first.** If an event is waiting for a response (for example heart rate over 130) and the next path step would let time pass, the arrow points at the urgent response first. The engine gained `EventDirector.Pending()`, with a test.
  - `src/ProcSense.Core/Events/EventDirector.cs`
  - `unity/Assets/Scripts/UI/Training/TrainingPath.cs`
  - `unity/Assets/Scripts/UI/Training/GuidanceArrow.cs`
- **Ward board:** a tick or Sign on one row is no longer swallowed by a recent press on another row. The debounce now applies only to the same item. `unity/Assets/Scripts/UI/Checklist/WardChecklistPanel.cs`
- **The city outside is hidden in the theatre again.** The visibility index was built mid-load. `unity/Assets/Scripts/Views/ExteriorVisibility.cs`
- **The room bootstrap no longer throws** when the room scene is closed. `unity/Assets/Scripts/Boot/RoomBootstrap.cs`
- **The QA harness was improved** (`unity/Assets/Editor/QA/ClickRun.cs`, `XrPoke.cs`). This is Editor-only and not in the APK.
