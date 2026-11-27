# Scenario play test in the Unity Editor — 27 November 2026

Played in the Editor (Boot scene, offline demo account, XR Device Simulator) on branch `myt1x54/scenario-testing` (= local main 16f10df4 with Sannan's `p3-transport-polish` and the Quest fixes). Training: S1 cholecystectomy (VAR-S1-A) through the contextual panels, then the rest of the correct run to the readiness decision; examination: S2 appendicectomy start. Snapshot of the code before any fix: branch `myt1x54/snapshot-27nov`.

## Findings

| # | Where | What happens | Why (found in code/scene) | Owner area |
|---|---|---|---|---|
| 1 | Patient bay, spawn | The player starts **inside the doctor**; the view is the doctor's white coat | "Doctor at the bay" stands at (0.20, 0, −1.25), 0.2 m from the default spawn anchor (0, 0, −1.40) | Sannan (scene) |
| 2 | Menus, every phase | **Many panels visible at once** at the main menu (training board, ward checklist, EMR, phone, results, notices) before any case starts | A background session exists at the menu, and every clinical panel shows whenever a session exists | UI / flow |
| 3 | Training, every step | **"Next: Identity confirmed"** — the guidance names the goal's done-state, not what to do | Guide labels are outcomes; the how-to text ("Admission tab: …") refers to the tablet, not to who to point at | Guidance (mine) |
| 4 | Training, late steps | After "ready for theatre" the guidance points **back to "Investigations"** | The board's objective picks the engine's scenario stages (S1.05, S1.07 …) which stay open; they are not trainee actions | Guidance (mine) |
| 5 | Training, ward checklist | **17 nurse steps cannot be done from anyone in the room** (ward checklist ticks and signature, gown/jewellery/aids/site marking/documents, blood sample): no nurse stands in the bay | Only the transport and wristband-visit nurses exist, and only briefly | Interaction (mine) + Sannan (character) |
| 6 | Training, after readiness | Nothing tells the trainee to go to theatre; the WHO checks are with the theatre team in the OT | No transfer prompt or arrow to the door | Guidance (mine) |
| 7 | Pop-up panel | A greyed action stays greyed after the step was done another way (e.g. the wristband) until the panel is reopened | The panel only redraws after its own button presses | Mine |
| 8 | Pop-up panel | **Subtitles cover the panel's buttons**; the wrist-menu bar floats in front of the panel | Subtitles and the panel are both placed just below the eyes | UI |
| 9 | Game-flow panel while playing | Pushed 35° to the left, **half off screen**, behind the doctor; overlaps the Hint panel | Fixed yaw offset, no overlap check | UI (mine) |
| 10 | Guidance arrow | Sits at the **bottom edge of the view**, mostly out of sight | 0.45 m below the eyes at 0.8 m is outside a comfortable field of view | Mine |
| 11 | Doctor | **Stiff half-raised arm pose** instead of a natural idle while "Idle_Loop" plays | The UAL1 mannequin idle retargeted onto Rocketbox bodies: arm Down-Up −0.48, fingers −0.9 (fists), feet wide. Same on every standing person | Sannan (animation) |
| 12 | Patient bay window | **Flat bright cyan rectangle** instead of the city | Exterior layer missing in the bay view (Editor) | Ruhan (environment) |
| 13 | Sign-in → room | For a moment the panels float in empty sky before the room loads | Menu built before the rooms finish loading | Flow |
| 14 | Surgery card | "Appendectomy" on the card, "Appendicectomy" under it | Wording | Mine |
| 15 | PlayMode test | `EquipmentDropTests` fails: an attached sensor moves ~12.5 cm (allowed 5 mm) | Sannan's new arm/pose motion moves bone-mounted sensors | Sannan |

| 16 | Results panel | The **patient's feet come through the results panel**; the tablet's dark body stays on the tray when its screen is hidden | The panel was only kept clear of walls at eye height; the tablet mesh is part of the room, not the panel | Mine (feet) / small (tablet body) |

## Fixed on `myt1x54/scenario-testing`

| # | Fix |
|---|---|
| 1 | `BayDoctor` searches for a clear spot (no collider, not in a mesh, >1.1 m from the bed, >1.2 m from the arrival anchors, >1 m from the nurses' anchors); the doctor now stands at (1.90, 0, 0.40) by the charting counter |
| 2, 13 | `PhasePanels` switches off every clinical panel's canvas outside a running case; the menu waits for the rooms to finish loading |
| 3, 4, 6 | The "next step" is the next open goal, then a ward checklist line, then a waiting goal; stages are never "next". It is shown as an instruction ("Next · the patient: Ask name and date of birth, read wristband, open notes, then confirm identity."); when everything at the bedside is done: "submit the patient to theatre". The arrow points at the ward checklist board or the tablet when no person or object owns the step |
| 7 | The pop-up panel redraws whenever the engine accepts an action |
| 8 | Subtitles sit lower and nearer (0.2 m below the eyes, 1 m away) |
| 9 | While playing, the game-flow panel is a low dashboard straight ahead, tilted to the eyes |
| 10 | The arrow is 0.28 m below the eyes |
| 11 | `RelaxedStance`: standing staff get their arms lowered to the sides and slightly forward, shoulders not rolled back, hands in a loose curl and a narrower stance (the UAL1 idle splays the arms on Rocketbox bodies). It runs before the nurse's reach and the staff gestures, so their IK still lands |
| 14 | Card reads "Appendix removal" / "Appendicectomy" |
| 16 | The menu/results panel is also kept clear at its lower edge (0.4 m below the eyes, with a wider margin) |

Still open: #5 (no resident nurse in the bay; ward ticks are done on the ward checklist board), #12 (cyan window), #15, and the tablet body on the tray outside a case.

## PlayMode baseline

Full PlayMode run with the fixes: 370 passed, 9 failed, 3 skipped, 1 inconclusive. The 4 `NurseVisitSceneTests` failures were caused by the first version of `RelaxedStance` (it ran after the nurse's IK and pulled her arm back); fixed by running it first, now 9/9 pass. The other failures fail **the same way on the untouched snapshot** (16f10df4): `NoRealtimeLightingTests` ×2 (RoomBootstrap: PatientBay not loaded), `ExteriorVisibilityTests` ×2 and `TheatreCellProbe` (city culling in the theatre), `EquipmentDropTests` (#15), `TabletShellTests(VAR-S1-B)` (case not approved for practice yet). EditMode: 570/570.

Editor-only, not a bug in the APK: "Place review panels on Play" was switched on in this PC's Editor settings (a review tool that puts every unplaced panel around the player); switched off for this test.

Examination mode: correct — no arrow, no board, no going back.

## Guided runs, 28 Nov (Unity Editor, `GuidedRun` QA tool)

Training: the tool did only what the guidance line said (forms filled with what the line names; waited when it said wait); 4 s of simulated time per press.

| Case | Result |
|---|---|
| VAR-S1-A, C, D, J (gallbladder, full path 92-97 steps) | A 100 passed, no refusals, no corrections |
| VAR-S2-F, G, PC, PD (appendix, full path 77-86 steps) | A 100 passed, no refusals, no corrections |
| VAR-S1-E, H, PB, VAR-S2-B, D (stop/redirect cases, 15-17 steps) | A 100 passed |
| VAR-S1-G (fasting breach, postpone) | **Content issue**: the recorded correct run itself scores F 0 ("postponed unnecessarily") with end state SAFE_BUT_DELAYED |
| STK-S1-D, STK-S2-B, VAR-S1-B | Not startable in training (not approved for practice) |
| SC-21 (no recorded path, goal guidance) | Guided through identity, history, fasting, examination; the ASA grade now comes from the case file; VTE, tests and the final decision still need a reviewed path |

Examination (recorded correct run, then submit): VAR-S1-A A 100 passed, VAR-S2-F A 100 passed; no arrow, no board, neutral text.

Found and fixed on the way: Murphy's test and the airway items were never named (the examination goal could not close); results not back, a medicine not given yet and a colleague answering a WHO item are now "wait" lines (pressing a WHO item early twice stops the case); form choices use the tablet's own words; the readiness decision no longer comes before the tests.

Still open: a reviewed path for the 32 SC cases (or training draws only cases with a path); VAR-S1-G scoring.

## 28 Nov, part 2: every approved case has a guided path; VAR-S1-G scoring fixed

- **VAR-S1-G (and VAR-S2-E, SC-32): engine fix.** A postponement in a case whose expected end is `delayed` was scored "postponed unnecessarily" (the engine only accepted `postponed`/`redirected`). `DecisionSubsystem.End` now treats it as the right decision; the end state stays SAFE_BUT_DELAYED. 13 golden expectations changed only by losing that penalty and gaining the decision credit. Engine version 0.0.20 -> 0.0.21 (DT-174 rule), lock updated.
- **SC cases.** SC-21 to SC-32 already had hand-authored `_correct_p1` runs; the training paths now use them. SC-1 to SC-20 (SC-4 is a draft) had none: `tools/golden/sc_paths.py` builds each from the case file on the shape of the existing scenario-card runs and keeps it only when the engine plays it to SUCCESS with no critical and no major item (it uses the engine's own feedback: the expected decision, the time of a missed escalation, contradicted checklist answers, results that come back late, a medicine the nurse refuses). 19 written; their novice/dangerous/edge paths derived (`paths.py --check`: all 256 behave as promised). **Engine-checked, not clinically reviewed.**
- Training paths: 64 cases. Credit baselines (100-point score) for all 64.
- Guided runs in Unity (only what the guidance says): SC-1 to SC-32 all **passed**; 28 A 100, SC-8 A 96, SC-31 B 82, SC-29 C 75 (the QA tool waits in 10-minute "Let time pass" steps, so some treatments are later than in the reference run). VAR-S1-G and VAR-S2-E A 100.
- Tool tests failing before this change too (not touched): generation numeric/packs, kb, request fuzz, verify_quest_config; `test_synth_heldout` passes on its own.
- **Not drawable in training:** STK-* stacked cases are never given to a *Beginner* (ScenarioPicker); choose Intermediate or Advanced. VAR-S1-B and SC-4 are DRAFT: the owner must approve them.
