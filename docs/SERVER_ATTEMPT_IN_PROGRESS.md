# Server attempt in progress (08–09 December 2026)

> **Do not merge this branch into `main`.** It holds unfinished work. It needs review, the full test suite, a Quest headset check and the owner's approval first.

## A. Purpose

Branch `server-attempt-in-progress` holds the work done on 08 and 09 December 2026 to make the simulation interactive and the AI conversation dynamic. It was paused on purpose before the demo of 10 December 2026, so the demo is **not** built from it. It is kept here so the work can be finished after the demo. Nothing on this branch is approved for production.

## B. Demo baseline

The demo uses the version that was already working before the 08–09 December tasks:

| | |
|---|---|
| Branch | `main` |
| Commit | `17347670` "test: launcher test uses the scene's launcher; note slow transport tests" |
| Hosted server | `https://procsense.onrender.com` reports this commit on `/health` |

This branch does not change `main`, the hosted server or its database.

**Headset note.** On 09 Dec 2026 (about 02:10 UTC) the demo build on the team Quest 3 was uninstalled. It had been signed on another machine, so Android would not let a new build replace it. A test build of this branch was installed instead. The app's headset files were copied to `D:\ProcSenseWork\quest_backup\20261209_0210` on the owner's laptop first. **For the demo, put the demo APK built from `main` back on the headset**, using the machine that built it.

## C. Work kept on this branch

It covers the commits from `979fbcb0` to the last commit on this branch, on top of `17347670`.

**Actions on the patient (Unity, `unity/Assets/Scripts/Performance/`)**
- Accepted actions play out on the visible patient (the Rocketbox body), not on the hidden stand-in used for clicks. Its Bip01 bones are mapped, and props are placed on the skin, which is measured from the body's mesh.
- Equipment and where it goes:
  - syringe on the forearm;
  - cannula on the back of the hand, where it stays;
  - pale green oxygen mask on the nose and mouth, where it stays;
  - thermometer at the ear;
  - glucose meter at the finger;
  - pen torch lighting the face;
  - breathing count;
  - sample pot and the sample bag;
  - consent form and signature, chart tick;
  - tablet, phone;
  - decision cards with letterbox bars across the view.
- The trainee's arm (`TraineeArm.cs`): a forearm in a rolled scrub sleeve and a blue-gloved hand, built from simple shapes. It reaches for each item, holds it, uses it and lets go. The elbow bends naturally, and the trainee leans in for things that are out of reach. It presses the abdomen in each quarter and rests on the chest while breaths are counted. Movements follow a slight arc rather than a straight line.
- Patient reactions: a nod, or a wince when touched.
- Patient on the bed (`Views/PatientProfiles.cs`, `Views/RestingArms.cs`): the body is lowered onto the mattress as measured (hips 2.7 cm above it), and the arms are lowered if a pose holds them in the air.

**Conversations**
- `ConversationScene.cs`: speaking to someone opens a cinematic scene with that character. The scene shows the exchange so far, offers the choices that fit the moment, and closes when the trainee walks away or after 40 s without anything happening.
- Staff (`StaffApproach.cs`): a standing staff member spoken to turns toward the trainee. If they are far away, they walk over using the existing Rocketbox walk loop and stop about 1.3 m away, then use the talking loop while the scene is open. They do not walk if the bed is in the way. The two loops moved to `unity/Assets/Resources/Animations/`, keeping their ids.
- Patient replies come from the existing team-dialogue service (Gemini), with the last turns as context.
- The trainee's words:
  - **written variations:** `Resources/Performance/phrasebook.json`, 23 conversations × 7 wordings, with the patient's name and the time of day filled in;
  - **live (when signed in):** `TraineeLines.cs` plus `POST /dialogue/organisations/{id}/trainee-lines` (`server/dialogue/trainee_lines.py`, prompt `prompts/dialogue/trainee_lines_v1.txt`). One Gemini call writes the words for every option on the card, from the case, the person spoken to and the last eight turns. It runs again after each reply. Measured 2 to 3 s locally. Any line with a number, too many words or quotation marks is dropped.

**Voice and modes**
- Voice mode requires signing in. Guests get menus only, and a signed-in user can switch back to menus.
- Speech-to-text and the replies use Gemini through the existing cloud provider; Sannan's voice fallbacks are merged.
- Speaking opens the conversation scene.

**Cases prepared ahead and the database (server)**
- Cases are generated in the background, kept in the database (migration `server/migrations/versions/0012_prepared_case.py`), deduplicated, exported and trimmed (DT-327).
- Moiz's server panels are merged.

**Other**
- A `.dockerignore` keeps local `.env` files and virtual environments out of any image built locally.
- Tests: Unity EditMode and PlayMode tests for the scenes, the frame capture (`PerformanceFrames`, explicit), and `server/tests/test_dialogue_trainee_lines.py`.

## D. Outstanding work

| Item | State |
|---|---|
| Trainee arm and hand | Built from primitives; no rigged hand model in the project (DT-333). Checked in Editor frames only |
| Staff walking and turning | Written; not seen in a frame or on the headset |
| Patient on the mattress | Body lowered and arms rest by measurement. In desktop frames the low window shadow still makes it look like floating. Check on the Quest (DT-331) |
| Live trainee dialogue | Works against real Gemini locally. Needs the deployed server; guests keep written lines |
| Quest microphone, speech and headset voice | Not tested on a headset |
| Quest animations, UI, scale and frame rate | Not tested. A build was installed on 09 Dec but never run with someone wearing the headset |
| Full PlayMode suite | Not run. Focused set: 63 passed, 1 failed. The failure was `PatientTransportSceneTests.MRI_modes_wait_for_Core_and_return` timing out at 180 s. That test is already noted as slow on `main`; it needs re-checking |
| EditMode suite | 612 passed, 1 failed. The failure was the controller path after the move; fixed after that run, but the suite was not run again |
| Server tests | 30 dialogue and gateway tests pass, but only when the local `server/.env` Gemini key is blanked. With the key set, the team-dialogue tests call the real cloud and fail. CI or the pre-push run must keep the key unset |
| CI (`task ci`) | Not run on this branch |
| Hosted deploy | Not done. Migration 0012 is not applied on the hosted database. Prepared-case and trainee-line routes are not on the hosted server (its `/health` shows `17347670`) |
| Render settings (Moiz) | Registry credential set to none (the server image was made public on 09 Dec). Check `LIVE_GENERATION=true`, `PREPARE_AHEAD=1`, `GOOGLE_ASR_MODEL=gemini-flash-lite-latest` |
| Clinical review of the new action animations | Not done |

## E. How to resume

```powershell
git fetch origin
git checkout server-attempt-in-progress
git log --oneline -12          # the latest commit is the one adding this document
```

- Branch: `server-attempt-in-progress`. It came from `feature/interactive-simulation` (last shared commit `7ec0abb9`).
- Demo baseline: `main` at `17347670`.
- Carry on from section D:
  1. Run the Quest build and the headset check.
  2. Fix what the headset shows.
  3. Run the full PlayMode suite and `task ci` with the local Gemini key unset.
  4. Get the owner's approval.
- Only then merge into `main`. The pre-push hook runs `task ci`, and a push to `main` redeploys the hosted server and applies migration 0012.

**Warning:** do not merge into `main` until the work in section D has been reviewed, tested on the headset and approved by the owner.
