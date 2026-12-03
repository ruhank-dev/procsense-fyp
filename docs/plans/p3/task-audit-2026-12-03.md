# P3 task audit, 3 December 2026

The P3 task tables were last ticked on 16 November. Work after that date was done on `myt1x54/scenario-testing` without ticking them. Each open task was checked against its own *Done when* line. A task is counted as Done only if the test or artefact named there exists on the branch and passed in today's runs: engine 1,444/1,444; backend 555 passed, 1 failed (stale schema file), 3 skipped; Unity EditMode 600 of 601 and PlayMode 379 of 401 (20 skipped tools and probes) on 3 Dec; of the 3 failures, `EquipmentDropTests` is the old logged one, and `QuestTest30NovTests` and `PatientTransportSceneTests.MRI_modes_wait_for_Core_and_return` passed when re-run alone. Tasks whose *Done when* needs a headset measurement (DC-13/DC-15), an owner approval or a manual check stay open.

Before: {'Done': 130, 'In progress': 44, 'Planned': 46}. After: {'Done': 165, 'In progress': 26, 'Planned': 29}.

## Now done (35)

| Task | Owner | Evidence |
|---|---|---|
| P3-SES-02 | Ruhan | Session.Check; xUnit ExamVerbsTests.Check_agrees_with_Apply_and_never_changes_the_session |
| P3-SES-09 | Ruhan | xUnit SessionResumeTests (same hash after resume; tampered log refused) |
| P3-SCN-07 | Ruhan | 63 cases APPROVED_FOR_ASSESSMENT; ContentGateTests asserts 63; QA runner 63/63 examination |
| P3-SCN-08 | Ruhan | SessionStarter substitution; xUnit SessionStarterTests |
| P3-SCN-10 | Ruhan | commit 5de7f688 (patient fits sex and age); EditMode PatientProfilesTests, PlayMode PatientProfilesSceneTests |
| P3-SCN-11 | Ruhan | docs/CI.md row 59 (case_catalogue_check) |
| P3-VOX-06 | Ruhan | PlayMode SpokenExamVoiceOnlyTests (identity, allergy, consent by voice in the examination, same outcome as the menu) |
| P3-VOX-08 | Ruhan | FlowVoiceIntents (hint, submit) in SpokenActionRouter; EditMode SpokenExamRulesTests, PlayMode MenuFlowTests |
| P3-VOX-13 | Ruhan | xUnit SpokenEquivalenceTests, VoiceOnlyExaminationTests |
| P3-EXM-09 | Ruhan | xUnit ExamVerbsTests, SpokenEquivalenceTests (hint cost and limit, submit, duplicate) |
| P3-RES-10 | Ruhan | xUnit GoldenAgreementTests (100 on every correct path) and ResultSummaryTests |
| P3-INT-03 | Sannan | Rocketbox nurse with wristband and preparation actions; reachable by panel; QA runner 63/63 both modes |
| P3-INT-04 | Sannan | Doctor character, SBAR escalation by panel; QA runner 63/63 both modes |
| P3-INT-05 | Sannan | Anaesthetist character, anaesthetic review by panel; QA runner 63/63 both modes |
| P3-INT-06 | Sannan | Porter and transport (PatientTransportView); PlayMode PatientTransportSceneTests |
| P3-ANI-01 | Sannan | docs/plans/p3/animation-inventory.md (commit of 15 Nov) |
| P3-ANI-02 | Sannan | CharacterPresenter on patient, nurse and staff; EditMode CharacterPresenterTests |
| P3-ANI-03 | Sannan | LookAtLimits; tests A_small_glance_moves_only_the_eyes, A_big_turn_fills_the_eyes_first... |
| P3-ANI-06 | Sannan | EditMode PatientReactionsTests, CharacterReactionsTests (reaction gated by engine findings) |
| P3-ANI-12 | Sannan | CharacterPresenterTests, CharacterEventStateTests, LookAt and reaction tests |
| P3-AST-04 | Sannan | Rocketbox nurse, doctor, anaesthetist, porter placed, addressable and animated |
| P3-UIX-03 | Moiz | Glass shader and GlassPanel; EditMode UiGlassTests, GlassBlurTests; seen in both eyes in the Quest tests 23 Nov to 2 Dec |
| P3-API-01 | Ruhan | Records in unity/Assets/Scripts/Bridge used by the gateway; EditMode P3ContractFixturesTests |
| P3-API-05 | Ruhan | pytest test_p3_contracts (request ids, duplicates marked), test_p3_api_db; gateway duplicate test |
| P3-API-06 | Ruhan | pytest test_p3_api_db: the report shows hints and verdict from the verified session |
| P3-API-07 | Ruhan | content/ui/ui_messages.json; validate_ui_messages.py and test_ui_messages.py in tools/ci/rules.yml |
| P3-API-08 | Ruhan | tests/contracts/p3/*.json read by pytest test_p3_contracts and EditMode P3ContractFixturesTests |
| P3-QA-01 | Ruhan | docs/audit/p3_matrix.md (acceptance matrix, refresh note P3-QA-01) |
| P3-QA-06 | Moiz | tag p3-rc1, docs/release/p3-rc1.md with checksum and tested/untested items |
| P3-NET-01 | Ruhan | ADR-0032 (network demonstration, laptop server, Quest tier) |
| P3-NET-07 | Ruhan | pytest test_lan_pairing, test_device_auth; PairingClient; headset paired on 2 Dec (POST /pairing/exchange 200) |
| P3-NET-10 | Ruhan | content/ai/compat.json; pytest test_lan_pairing; EditMode HeadsetNoticeSessionTests (mismatch banner) |
| P3-NET-11 | Ruhan | pytest test_lan_demo_db (LAN session uploads and verifies on the laptop) |
| P3-NET-12 | Ruhan | server/routers/headset_ws.py; pytest test_lan_demo websocket test |
| P3-NET-15 | Ruhan | pytest test_lan_integration.test_pin_accepts_the_laptop_certificate_and_refuses_another |

## Still open (55)

| Task | Owner | Status | Why still open | Done when |
|---|---|---|---|---|
| P3-MNU-02 | Sannan | In progress | built; headset measurement, owner approval or manual check outstanding | Menu scene renders under 1 ms extra GPU on desktop profiler and has no realtime shadows |
| P3-MNU-06 | Moiz | Planned | not built or only partly built | No black frames longer than 100 ms between fade and first room frame (desktop) |
| P3-SCN-12 | Owner | Planned | not built or only partly built | Gap DT-276 closed with the transcription, or kept open and named in the results screen's "About this case" line |
| P3-VOX-11 | Ruhan | Planned | built; headset measurement, owner approval or manual check outstanding | The check passes with the laptop's internet unplugged and again with the laptop's Wi-Fi off |
| P3-INT-02 | Sannan | Planned | not built or only partly built | Each sends the same request as the menu |
| P3-INT-07 | Sannan | In progress | not built or only partly built | Each item usable or clearly a prop |
| P3-INT-08 | Sannan | In progress | not built or only partly built | Submission has a visible handover |
| P3-ANI-07 | Sannan | In progress | not built or only partly built | Used by nurse, porter and doctor flows |
| P3-ANI-11 | Sannan | In progress | built; headset measurement, owner approval or manual check outstanding | Measured animation CPU time recorded in DC-13 results |
| P3-AST-01 | Sannan | Planned | not built or only partly built | Table current; every row has a licence entry or "own script" |
| P3-AST-05 | Sannan | In progress | not built or only partly built | Each item imported with prefab, collider and licence/provenance |
| P3-AST-06 | Sannan | In progress | built; headset measurement, owner approval or manual check outstanding | Owner approves capture |
| P3-AST-09 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | `restore_environment.ps1` verifies all files on a fresh clone |
| P3-UIX-10 | Moiz | In progress | built; headset measurement, owner approval or manual check outstanding | Owner approval recorded |
| P3-SND-09 | Moiz | In progress | built; headset measurement, owner approval or manual check outstanding | Settings recorded; CPU audio time measured in DC-13 |
| P3-API-04 | Ruhan | Planned | not built or only partly built | Fault-injection tests for each client |
| P3-QA-03 | Ruhan | Planned | not built or only partly built | Report written with commit hash |
| P3-QA-05 | Ruhan | Planned | not built or only partly built | Comparison sheet in `docs/qa/` |
| P3-QA-07 | Team | Planned | not built or only partly built | Findings report and fixes |
| P3-QA-08 | Owner | Planned | not built or only partly built | Decision recorded |
| P3-PRF-01 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | APK builds; production builds free of the define (test); on-device behaviour checked in DC-13 |
| P3-PRF-02 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Result file `docs/testing/results/DC-13.md` part A |
| P3-PRF-03 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Part B recorded with the sweep CSVs |
| P3-PRF-04 | Owner | Planned | built; headset measurement, owner approval or manual check outstanding | Decision recorded with the numbers |
| P3-PRF-05 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Desktop captures identical before/after (`docs/qa/quest2_performance_results.md` section 3); tests green; merged after DC-13 shows no regression |
| P3-PRF-06 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Level visible in OVR Metrics; owner accepts edge sharpness from headset photos; production level set |
| P3-PRF-07 | Ruhan | Planned | built; headset measurement, owner approval or manual check outstanding | Per-room realtime light count within the budget; capture comparison accepted |
| P3-PRF-08 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Draws in the bay drop by the corridor's and OT's share; no popping at doors (DC-13) |
| P3-PRF-09 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Occlusion data committed (done); no popping in the headset walkthrough (DC-13) |
| P3-PRF-10 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Skinning decision from measured CPU/GPU times |
| P3-PRF-11 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Visible in both eyes on Quest (DC-13); cost within budget; desktop look unchanged |
| P3-PRF-12 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Draws per view recorded before/after with `QuestRenderStats` and on device |
| P3-PRF-13 | Ruhan | Planned | built; headset measurement, owner approval or manual check outstanding | Chosen scale recorded with headset photos of text panels |
| P3-PRF-14 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Part C recorded; owner accepts |
| P3-PRF-17 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Tables filled with DC-13 numbers; "Not measured on Quest" removed only where measured |
| P3-PRF-21 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | City not drawn where no window or door can show it (V1 -49 %, V9 -72 % on desktop); Quest confirmation and no popping on the headset in DC-13 |
| P3-PRF-22 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Desktop (9 Nov 2026 UTC): walkthrough of 3,600 frames and 4,752-pose sweep against an unculled render; only the 24 theatre east-end poses differ by more than 0. |
| P3-PRF-24 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Desktop: B29 within 0.5 ms of B28 on the continuous walkthrough, no visible change; CPU cost and no popping people on the headset pending (DC-13) |
| P3-PRF-25 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Desktop captures unchanged; B3 shows the two effects cost about 14 % of desktop frame completion; GPU saving on Quest not measured |
| P3-PRF-26 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Android build succeeds and runs without pink materials (headset check pending); variant count recorded in `quest2_render_config_audit.md` |
| P3-PRF-27 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Desktop capture with the same ASTC format differs by a mean under 0.8/255; text sharpness on the headset pending |
| P3-PRF-31 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Part B/C results in `docs/testing/results/DC-13.md` (DT-283); the 20 to 30 FPS report stays unverified until then |
| P3-PRF-32 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Numbers and headset photos recorded; owner decides (DT-284, DT-286) |
| P3-NET-05 | Ruhan | Planned | built; headset measurement, owner approval or manual check outstanding | Rule created and removed cleanly on Windows 11; documented |
| P3-NET-06 | Moiz | In progress | built; headset measurement, owner approval or manual check outstanding | Headset lists the laptop within 5 s on the same Wi-Fi (DC-15) |
| P3-NET-09 | Ruhan | Planned | not built or only partly built | Fault-injection tests (delay, drop, duplicate, out-of-order) for ASR, action, orders, dialogue, TTS |
| P3-NET-13 | Ruhan | Planned | built; headset measurement, owner approval or manual check outstanding | Start check names the model and the mode; secret never logged (test) |
| P3-NET-14 | Ruhan | Planned | built; headset measurement, owner approval or manual check outstanding | Offline start uses the cache or the authored pool with a message |
| P3-NET-16 | Ruhan | Planned | built; headset measurement, owner approval or manual check outstanding | A teammate follows the guide on a fresh clone without help (recorded) |
| P3-NET-17 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Result file with times and pass/fail per row |
| P3-EXT-01 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Numbers in `docs/testing/results/DC-13.md`; decision whether EXT continues (skip if the saving is negligible) |
| P3-EXT-04 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Variant exists; original city objects untouched; desktop original captures identical; headset check of B17 against B0 pending (DC-13) |
| P3-EXT-05 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Comparison sheet with difference metrics (single-eye views done) |
| P3-EXT-06 | Sannan | Planned | built; headset measurement, owner approval or manual check outstanding | Register items closed; headset notes recorded |
| P3-EXT-09 | Ruhan | In progress | built; headset measurement, owner approval or manual check outstanding | Desktop: tier default and recoverability tests green; headset comparison pending (DC-13, P3-PRF-31) |
