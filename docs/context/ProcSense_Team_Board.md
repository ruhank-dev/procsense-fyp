# 🩺 ProcSense · Team Board (v2 — walkthrough edition)

> **Master medical source:** ProcSense_Medical_Walkthrough_v5_1.pdf (READY FOR CLINICIAN VALIDATION — not approved). Full detail: Master Plan · Implementation Guide · ProcSense_Content/ · Data Source Inventory · Change Report.

| 🗓️ Start | 🚩 Feature freeze | 🧊 Code freeze | 🎬 v1.0 | 🎓 Submit |
|---|---|---|---|---|
| Tue 29 Sep | Fri 4 Dec | Fri 18 Dec | Sat 26 Dec | Thu 31 Dec |

> **Status addendum — 27 Oct 2026 (evening): hospital bed accepted, PatientBay lighting next.** The bed in the patient bay was rebuilt (moulded frame, slate-blue cover, simulated pillow) and accepted by the owner; 17,006 triangles and 3 draw calls by Editor count, headset frame time not measured (DT-255, Sannan). The `ComfortTests` setup now waits for the room to finish loading. The PatientBay lighting, reflection and rendering overhaul (DT-256) is in progress and waits for the owner's approval before it is committed.
>
> **Status addendum — 27 Oct 2026 (later): spoken orders in Unity, retired plans removed, clinical content accepted for the prototype.** The Quest client now uses the order route: an order panel shows the reader (Gemma Cloud or the offline grammar), the read-back and Yes/No, clarifying options and missing-detail choices; only the trainee's yes releases a signed single-use ticket, and the engine validates the applied action (built and tested without a headset; Sannan's DC-08 headset checks are NOT RUN). The retired classifier plans (E60 and three steps) were deleted (ADR-0029): 67 feature plans, 279 steps, 126 steps in the Ruhan and Moiz inventory. The owner accepted the AI-reviewed clinical content for the educational prototype; that is not a clinician's sign-off.

> **Status addendum — 27 Oct 2026 (spoken orders, demonstration, plans):** spoken orders are read by one semantic Gemma 4 31B Cloud call with the offline grammar as the fallback (ADR-0028); 97.4 percent as labelled on a frozen AI-authored held-out set, no confirmation bypass; `order_fallback` is ON for the controlled FYP demonstration only, on the owner's acceptance of that synthetic evaluation (EX-18 waived, not done); the demonstration profile is `server/demo/synthetic-fyp-demo.env`. Sannan's headset checks (DC-08 to DC-11) are still NOT RUN, no clinician has reviewed the clinical content, and the Unity client does not call the order route yet. Feature plan files now carry `✅ `. Current state in one page: `ProcSense_Current_State.md`.

> **Status addendum — 22 Oct 2026 (speech evaluation APPROVED):** the contract fix for long evidence (DT-247) and a fresh 32-item partial-credit set closed the one held-out v2 miss (27/32 = 84.4 percent against 0.80, 32/32 valid replies, 0 length rejections). The architecture ASR, Gemma semantic evaluation, authoritative simulator state and evidence, deterministic graded scoring, VR feedback is final and the `speech_evaluation` gate is ON; s22 and C37 are closed. Synthetic evidence, not independent; the real Quest and ASR check is DC-10 (Sannan). Change Report row 153.

> **Status addendum — 21 Oct 2026 (held-out v2):** after one prompt refinement the Gemma speech evaluator was scored once on a brand-new held-out set against criteria fixed beforehand: both blocking criteria and every other criterion passed (recall 99.0 percent, precision 100 percent, 0 critical physical completions) except the controlled partial-credit bands, 25/32 against 0.80, one item short. NOT APPROVED yet, the owner decides (DT-246, DT-247). Change Report row 152.

> **Status addendum — 21 Oct 2026 (final held-out acceptance):** the Gemma speech evaluator was scored once on a fresh frozen held-out set against criteria fixed beforehand: safety, recall, schema, partial credit and latency passed; precision (92.5 percent against 0.95) and the two zero-tolerance marks (non-performed credit, ordinary credit on critical content) did not, so it is NOT APPROVED and waits for the owner (DT-246). The real Quest and ASR test is DC-10 in Sannan's checklist. Change Report row 151.

> **Status addendum — 21 Oct 2026 (speech architecture):** ASR, Gemma semantic evaluation, authoritative simulator state and evidence, deterministic graded score, VR feedback is now the architecture (ADR-0025); the classifier, critical-mass cap and gate stack was removed. Development result is synthetic, not independent evidence; gate OFF. Change Report row 150.

> **Status addendum — 18 Oct 2026, third session (safety, models, handoff):** the classifier credit path is two-head and assertion-checked (0 false credits on the frozen challenge set, still OFF), Qwen 3.5 4B replaces the 9B everywhere in production, `docs/testing/SANNAN_EXTERNAL_TESTING.md` is the single list of every test and acceptance that needs Sannan or another outside actor, and all 269 steps are reconciled (`docs/plans/task-reconciliation.md`). Change Report decisions 122 to 125.

> **Status addendum — 18 Oct 2026 (targets, safety, the AI-judged classifier evaluation, reconciliation):** the side-of-body and denied-pain checks run in code on every generated package; live speech (2.19 s), the AI debrief (93.8 percent accepted, 89.6 percent within 8 s), the plan composer, the performance interpreter, the text critic (held-out set) and the three-character lab (3.77 s) now meet their gates and are switched on; the classifier was evaluated on two AI-judged synthetic sets (not independent, not validation: TF-IDF equals or beats the embedding head, the head and its guards were improved, critical sentences credited under an ordinary act 5 to 0) and stays off; a patient twin, 48 wrong-path goldens for the P1 cases (142 goldens, engine 0.0.9) and LOINC and ICD-11 tables were built; `docs/plans/task-reconciliation.md` states, for every one of the 97 P1 and P2 steps, who owns it, what exists, how it was checked and what is open. Needs a person: the independent classifier set, consent and participants for the studies, clinician review (events, handover items, quiz questions, codes), Sannan's Unity and headset steps, the laptop, free disk and a compiler for Pulse, the owner's acceptance of the MedGemma terms.

> **Status addendum — 18 Oct 2026 (English only):** A language feature was retired by the owner: its feature, step and deferred-task item are gone and 68 feature plans remain (Change Report decision 117). Local `task ci` is the required validation while GitHub Actions cannot start jobs (docs/CI.md).

> **Status addendum — 17 Oct 2026 (the AI features, the classifier, the theatre extension):** the model layer, dialogue, speech, the AI debrief, the communication classifier (sentence embeddings + logistic regression with a critical-content guard, ADR-0012), the learning analytics, the gate (`content/ai/features.json`), the intra-operative events and recovery handover of the theatre extension, 16 P1 case goldens (engine 0.0.7) and the labelling toolkit are built and tested (Ruhan). SBAR_ELEMENT is now a critical act in the engine (a speech-only credit for b11 was possible before). The classifier is evaluated only on synthetic, model-written data and stays OFF until an independent set exists: two authors per split, a second labeller and an adjudicator are needed (owner to name them, DT-210). Sannan: Unity scenes for Sign Out, the intra-operative events and the recovery bay, the specimen container and recovery set-up assets, headset runs. Clinician: the 4 extension events and the 12 recovery items. Decision log rows 109 to 114; DT-203 to DT-216.

> **Status addendum — 16 Oct 2026 (local AI models):** Ollama 0.40.5 and the two chosen models (`qwen3.5:4b-q4_K_M` live, `qwen3.5:9b-q4_K_M` offline batch) are installed on the desktop and the benchmark harness `tools/ai/benchmark.py` exists; first measurements on the idle desktop are in `docs/ai-roadmap-status.md` section 0b. **No AI feature uses a model yet.** The patient has a new approved intent, `cannot_recall`. Open: the blind quality rating (DT-187, Ruhan, later), the laptop and speech/Unity co-residency runs (DT-188). Decision: ADR-0010; log row 91.

> **Status addendum — 12 Oct 2026:** the clinical-logic, physiology and simulation-workflow steps, the case-library steps s02 to s06, the scoring and debrief steps, the Event Director, the grounding validator and the per-character AI context are built and tested (CI all green). Items needing a clinician are in `docs/research/clinician_signoff.md` (Q1 to Q13) and are awaiting sign-off, never assumed. What is AI, what is rules, and what is blocked is in `docs/ai-roadmap-status.md`. Decision log rows 40 to 52 in the Change Report.

> **Planning addendum — 12 Oct 2026 (planning only, nothing implemented):** the plan for every AI feature (A1 to E65) and for dataset-driven live scenario generation is in `docs/architecture/` (start at its README; canonical file `procsense_full_pipeline.json`). New plan modules: `p1-dataset-analysis`, `p1-live-scenario-generation`, `p2-ai-learning-analytics`, `p2-ai-advanced-simulation` (milestones M14, M15). Clinician answers no longer gate any step (INSTRUCTIONS 8i revised, ADR-0008). Next step when implementation is approved: `p1-dataset-analysis-s01`. Decision log rows 53 to 56.

> **Second pass — 12 Oct 2026 (planning only):** every feature (69) now has a complete implementation plan in `docs/plans/features/` (coverage audit 69 of 69), the scenario composer is an explicit AI component, personalisation has its own module (`p1-personalisation`), AI infrastructure and the dual-GPU benchmark have theirs (`p1-ai-infrastructure`, milestone M16). Decision log rows 57 to 63. **Start at `docs/index.md`.** Pipeline diagrams for Synverk: `docs/architecture/flows/`.

> **Status addendum — 10 Oct 2026:** the project owner moved **all data work ahead of the remaining engine and VR work** (see `docs/plans/p0/data-first-order.md`, ADR-0002) and allowed clearly labelled synthetic ultrasound images with matching reports as a fallback when no real dataset fits, after clinician review (ADR-0003). The weekly checklist below is history; no deadlines apply.

> **Status addendum — 09 Oct 2026** (the line above is the v2 original and is kept): the project owner treats all existing medical research and clinical workflows as **clinician-approved** (walkthrough first on 07 Oct, extended 09 Oct). Hospital-specific values and open source conflicts still need input. History: `ProcSense_Change_Report.md` §G.

## 📌 Where the build stands (09 Oct 2026)

| Area | Status |
|---|---|
| Plans | Tier → phase → step files in `docs/plans/` (221 step files). Postponed / outstanding work: `docs/deferred-tasks.md` |
| Walking skeleton 1 | Steps 1–9 approved (content, clock/RNG, session/log, loader/patient state, observable/CLI/replay, identity + allergy, history questions, sensors + vitals); step 9 (official golden run) approved — headless part of skeleton 1 complete; Unity/Quest steps 10–15 remain |
| Step 1 follow-ups now planned | Nurse wristband replacement + missing band (s18), robust spoken identity (s19), 3D nurse (characters s08), VR + tablet fallback (UI s12), nurse voice (audio s06) |
| Repository | `github.com/ruhank-dev/procsense-fyp` (transferred from Myt1x54) |
| Skeleton 1 loose ends | Nurse wristband engine (s18) approved: mismatch fix, missing band, allergy band, three new golden runs. Robust spoken identity (s19) approved. Both skeleton-1 loose ends are closed |
| CI/CD | GitHub Actions CI is green (Linux + Windows). Teammates push **directly to `main`** after `task ci`; a pre-push hook runs the same checks locally and CI re-checks on GitHub. Real server-side protection is not available on this private free-plan repo (`docs/TEAM_GIT_WORKFLOW.md`, `docs/CI.md`) |
| Working rules added | Git commands with every hand-off; prompt history; deferred-task register; `docs/context/` kept in sync; times in UTC (INSTRUCTIONS §3, §8e–§8i) |

> **8 Dec 2026:** generated cases now play in Instruction and Quiz mode after sign-in (ADR-0033). Not committed, not deployed, not headset-tested. Fixed: the engine passed a trainee who operated on a patient who had to be postponed or redirected. For Sannan: microphone permission is now requested, please test voice (DT-323).

## 🧭 Rules everyone follows

- The trainee **recognises, communicates and initiates**; a clinician confirms; a nurse administers. No trainee dosing.
- Never type clinical numbers into code — read them from `ProcSense_Content/`.
- Every content item has an evidence type: **A** source · **B** interpretation · **C** institution decides · **D** game design value.
- Appropriate postponement is a **success** end state.

## 🏥 The 15 steps

| Step | Name | P | Build guides |
|---|---|---|---|
| 1 | Patient arrival and identification | P0 | B-R11, B-S7, B-S9, B-M11, B-M18 |
| 2 | Asking questions (the history) | P0 | B-R6, B-R3, B-S10, B-M3, B-M19 |
| 3 | Checking vital signs | P0 | B-R13, B-R18, B-S9, B-S10 |
| 4 | Examining the patient | P0 | B-S9, B-S2, B-M3 |
| 5 | Risk and anaesthetic assessment | P0 | B-R12, B-M20, B-M12 |
| 6 | Choosing the tests | P0 | B-R16, B-M13, B-S7 |
| 7 | Getting and understanding the results | P0 | B-M13, B-S10, B-R17, B-M20 |
| 8 | Deciding, treating and optimising | P0 | B-M14, B-R17, B-R13, B-R18, B-R14 |
| 9 | Consent | P0 | B-R6, B-M3, B-R3, B-S10 |
| 10 | Preparing the patient (ward/ED checklist) | P0 | B-R15, B-S10 |
| 11 | Theatre preparation | P0 | B-S9, B-S1, B-R15, B-R14 |
| 12 | Transfer and handover (SBAR) | P0 | B-R16, B-M15, B-R8 |
| 13 | WHO Sign In (before the patient goes to sleep) | P0 | B-R15, B-S10, B-R4 |
| 14 | WHO Time Out (before the first cut) — the finish line | P0 | B-R15, B-S10 |
| 15 | WHO Sign Out and handover to recovery (optional) | P1 | B-R15, B-M15, B-R9, B-S12 |

## 🏁 End states

- **Ready for incision — safe** — All blockers resolved; correct pathway
- **Appropriately postponed (S1)** — Correct reason found and communicated — counts as SUCCESS
- **Appropriately redirected** — Diagnostic diversion (suspected ectopic → gynaecology); cholangitis → biliary drainage; inflamed gallbladder → acute pathway
- **Safe but delayed** — Right outcome with avoidable delays
- **Safety failure** — A blocker was violated or a life-threatening event missed

## 🧑‍⚕️ P0 cases (17)

VAR-S1-A · VAR-S1-PB · VAR-S1-E · VAR-S1-B · VAR-S1-C · VAR-S1-D · VAR-S1-G · VAR-S1-H · VAR-S1-J · VAR-S2-PC · VAR-S2-PD · VAR-S2-B · VAR-S2-D · VAR-S2-F · VAR-S2-G · STK-S1-D · STK-S2-B

P1: remaining 10 variants + 6 stacked cases · P2: SC-1..SC-20

## 👥 Who owns what

| | Focus | New in v2 |
|---|---|---|
| 🟢 Ruhan | Core, physiology, events, checklist engine, main AI | B-R17 decision & priority engine · B-R18 NEWS2/sepsis engine |
| 🔵 Sannan | Unity, XR, 3D, UI, builds | B-S12 theatre extension scenes (P1) |
| 🟠 Moiz | Content, schemas, labs, medicines, scoring, cases, review | B-M18 content pipeline · B-M19 case library · B-M20 calculators |

## 🗺️ Timeline

> **Note (09 Oct 2026):** the owner confirmed **no deadlines** (matching `docs/plans/README.md`: "Full scope, no deadlines"). The dates below are kept only as history (DT-035). GATE 1 (Step 1 playable on Quest, Fri 9 Oct) is **not met**: Step 1 logic runs headless; Unity/Quest are not installed yet (DT-024).

| Week | Work | Milestones |
|---|---|---|
| W1 Tue 29 Sep–Sun 4 Oct | Kickoff; Core kernel; Unity project + XR rig; schemas v1 (done per original plan) | — |
| W2 5–11 Oct | Walkthrough integration: content package + traceability (B-M18); 15-step model; Step 1 on Quest | GATE 1 Fri 9 Oct: Step 1 playable on Quest |
| W3 12–18 Oct | Steps 2–4 (history with hidden facts, vitals/NEWS2, examination); NEWS2/sepsis engine (B-R18) start; calculators (B-M20) start | CRG-1 Wed 14 Oct: Steps 1–7 + institutional decisions 1, 4, 5, 6, 10, 11 · GATE 2 Fri 16 Oct: Steps 1–4 + ordering headless |
| W4 19–25 Oct | Steps 5–8: lab realism + critical calls (B-M13), medicine request workflow (B-M14), decision engine (B-R17) start | — |
| W5 26 Oct–1 Nov | Steps 9–14 for S1; WHO exact wording; ward checklist; theatre stations | CRG-2 Wed 28 Oct: Steps 8–15 + decisions 2, 3, 8, 9, 12 · GATE 3 Fri 30 Oct: S1 Steps 1–14 end-to-end with VAR-S1-A and VAR-S1-PB |
| W6 2–8 Nov | Problem registry, ladder, clashes; deterioration clocks; S1 P0 variants B, C, D, E, G, H, J | GATE 4 Fri 6 Nov: physiology + decision engine |
| W7 9–15 Nov | What-if library (P0-bound branches), event visuals; STK-S1-D | CRG-3 Wed 11 Nov: what-ifs, stacked cases, S2 P0 · GATE 5 Fri 13 Nov: all S1 P0 cases |
| W8 16–22 Nov | S2 build (overlap, triage, early analgesia); AI P1 work | GATE 6 Fri 20 Nov: AI keep/cut + Step 15/extension keep/cut |
| W9 23–29 Nov | S2 P0 cases incl. Usman deterioration timeline and STK-S2-B | CRG-4 Wed 25 Nov · GATE 7 Fri 27 Nov: S2 end-to-end |
| W10 30 Nov–6 Dec | End states, timeline debrief, scoring weights; regression | GATE 8 Fri 4 Dec: FEATURE FREEZE |
| W11 7–13 Dec | Clinical validation playthroughs (Part I checklist A–G); content-only P1 cases if validated | CRG-5 Wed 9 Dec · GATE 9 Fri 11 Dec |
| W12 14–20 Dec | Performance, full test pass | GATE 10 Wed 16 Dec · GATE 11 Fri 18 Dec: CODE FREEZE |
| W13 21–27 Dec | rc1 Mon 21; rehearsal Wed 23 | GATE 12 Sat 26 Dec: v1.0 |
| W14 28–31 Dec | Clean-machine test Tue 29; sign-off Wed 30 | SUBMIT Thu 31 Dec |

---

## 📆 W2 5–11 Oct

> 🚩 GATE 1 Fri 9 Oct: Step 1 playable on Quest

**🟢 Ruhan**
- [ ] Core: 15-step IDs, identity unlock rule, request-only medicine verbs (B-R11) — *identity unlock rule built and approved (step 6); the rest not started*

**🔵 Sannan**
- [ ] Step 1 bedside on Quest: wristband rotate-to-read, allergy band, nurse (B-S7/S9)

**🟠 Moiz**
- [ ] Import content package + traceability CI (B-M18)
- [ ] Schemas for Step/FlowStage/WhatIf/StackedCase/Patient/LabResult (B-M11)

## 📆 W3 12–18 Oct

> 🚩 CRG-1 Wed 14 Oct: Steps 1–7 + institutional decisions 1, 4, 5, 6, 10, 11 · GATE 2 Fri 16 Oct: Steps 1–4 + ordering headless

**🟢 Ruhan**
- [ ] NEWS2 Scale 1/2 + NG253 tiers (B-R18)
- [ ] Hidden-fact disclosure for Step 2 (B-R3/B-R11)

**🔵 Sannan**
- [ ] Steps 2–4 UI: clerking note, monitor + pleth, breathing animation, exam hotspots (B-S10/B-S2)

**🟠 Moiz**
- [ ] Calculators: AIR/AAS/Alvarado, TG18, ASGE, ASA, STOP-BANG (B-M20)
- [ ] CRG-1 pack: Steps 1–7 + decisions 1,4,5,6,10,11 (B-M17)

## 📆 W4 19–25 Oct

> 🚩 —

**🟢 Ruhan**
- [ ] Decision engine: 5 outcomes + master decision (B-R12/B-R17)
- [x] Gemma-first speech evaluation end to end (p1-ai-language-s22, ADR-0025): APPROVED 22 Oct 2026 on synthetic held-out and partial-credit evidence (each set scored once), gate `speech_evaluation` ON, replaces the items below. The classifier, cap, cues, assertion layer, `/interpret` and the earlier reader were removed; the headset checks (DC-09, DC-10, Sannan) and the transcript privacy decision (DT-248) are the remaining outside items
- [x] (retired by ADR-0025) Speech interpretation against the scenario state (ADR-0022, built and tested 19 Oct; headset and independent evidence outstanding): engine context and eligibility (p1-ai-language-s10), `/interpret` service with deterministic validation (s11), clarification and menu fallback with the Unity script (s12), dialogue safety (s13), benchmark and the `speech_interpretation` gate, OFF (s14)
- [x] (retired by ADR-0025) Speech recall and unsafe-speech hardening (p1-ai-language-s15, s16; ADR-0022 addendum, ADR-0023; built and tested 20 Oct, synthetic): engine thresholds from the classifier head, cap 0.05, audit of every layer, metamorphic sets, mutation-tested guards, the engine checks the waiting question and read-back; independent review (EX-01 part B) and the headset checks outstanding, gate OFF
- [x] (retired by ADR-0025) Ollama Cloud semantic reader behind strict validation (p1-ai-language-s18, ADR-0024; built and tested 20 Oct, behind two OFF switches; recall not better than the shipped path; model comparison, live run, privacy decision, independent review and the headset checks outstanding)

**🔵 Sannan**
- [ ] Order panel, tubes + bedside labelling, results panel with H/L + comments + phone (B-S9/S10)
- [ ] Wire the SpeechInterpretation script (built 19 Oct) into the scene and run headset check DC-09 (`docs/testing/SANNAN_EXTERNAL_TESTING.md`)

**🟠 Moiz**
- [ ] Lab realism: artefacts, critical calls, acknowledgement blocker (B-M13)
- [ ] Medicine request→confirm→administer + 3 checks (B-M14)

## 📆 W5 26 Oct–1 Nov

> 🚩 CRG-2 Wed 28 Oct: Steps 8–15 + decisions 2, 3, 8, 9, 12 · GATE 3 Fri 30 Oct: S1 Steps 1–14 end-to-end with VAR-S1-A and VAR-S1-PB

**🟢 Ruhan**
- [ ] WHO exact wording + extensions + green lights (B-R15)

**🔵 Sannan**
- [ ] Steps 9–14 scenes: consent, ward checklist, theatre stations, transfer, Sign In/Time Out board

**🟠 Moiz**
- [ ] Cases VAR-S1-A and VAR-S1-PB playable (B-M19)
- [ ] CRG-2 pack: Steps 8–15 + decisions 2,3,8,9,12

## 📆 W6 2–8 Nov

> 🚩 GATE 4 Fri 6 Nov: physiology + decision engine

**🟢 Ruhan**
- [ ] Problem registry, priority ladder, clash checker (B-R17)
- [ ] Deterioration clock + patterns (B-R13)

**🔵 Sannan**
- [ ] Patient visuals: jaundice, pallor, rash, opioid sedation (B-S2)

**🟠 Moiz**
- [ ] S1 P0 variants B, C, D, E, G, H, J (B-M19)


> 📌 **7 Nov 2026 (later): owner decisions D1-D7 (ADR-0032).** All 63 cases in both modes; demo = standalone Quest ⇄ Wi-Fi ⇄ laptop server ⇄ Ollama Cloud (setup guide `docs/setup/quest_laptop_cloud_demo.md`, plan p3-18); voice in both modes; 100-point score and grades; 3 hints × 5 points; Submit to OT ends the exam. **Sannan:** build `task unity-build -- diag` on branch `quest-perf/d7-optimisations` and run DC-13 (guide `docs/qa/quest2_sannan_benchmark_guide.md`): the sunlight shafts and dust are back on Quest and must show in both eyes. **Moiz:** P3-NET-02/03 address policy and endpoint, P3-UIX-11 status chip. **Ruhan:** P3-NET-04/05/07/13 laptop server, P3-SCN-07 examination pool, P3-RES-10 grades.

> 📌 **7 Nov 2026: P3 planned.** The final game integration roadmap is in `docs/plans/p3/` (170 tasks; owners as in the front-end split). First moves: Sannan merges `sannan47/doors-bedside-monitoring` into `main` (P3-SES-01) and runs the Quest 2 benchmark part A (DC-13); Ruhan adds the engine `Check` query (P3-SES-02) and the case catalogue (P3-SCN-02); Moiz starts the UI tokens (P3-UIX-01); the owner decides D1-D7.

## 📆 W7 9–15 Nov

> 📌 **14 Nov 2026 (UTC): training board.** Core lists goals and checklist lines that are not needed (with the reason) and the blockers stopping an action, in training only (DT-298). The Unity training board (P3-TRN-03) shows objective, progress, steps, how-to (menu or voice) and feedback, and is hidden in the examination. **Moiz:** summon icon (P3-TRN-04) and tick/chime (P3-TRN-05) on top of `Scripts/UI/Training/TrainingBoardView.cs`. **Sannan:** headset readability of the board (it stands beside the bed, anchor `TrainingBoardAnchor`).

> 🚩 CRG-3 Wed 11 Nov: what-ifs, stacked cases, S2 P0 · GATE 5 Fri 13 Nov: all S1 P0 cases

**🟢 Ruhan**
- [ ] What-if branches as data + teaching events (B-R14)

**🔵 Sannan**
- [ ] Event visuals, corridor event, equipment faults

**🟠 Moiz**
- [ ] STK-S1-D cholangitis case; CRG-3 pack (what-ifs, stacked, S2 P0)

## 📆 W8 16–22 Nov

> 🚩 GATE 6 Fri 20 Nov: AI keep/cut + Step 15/extension keep/cut

**🟢 Ruhan**
- [ ] AI P1 (dialogue, ASR) — keep/cut at Gate 6

**🔵 Sannan**
- [ ] S2 scenes: ED cubicle, triage, early analgesia; voice client (P1)

**🟠 Moiz**
- [ ] S2 cases VAR-S2-PC, -B, -D, -F, -G

## 📆 W9 23–29 Nov

> 🚩 CRG-4 Wed 25 Nov · GATE 7 Fri 27 Nov: S2 end-to-end

**🟢 Ruhan**
- [ ] Sepsis timers + lateness for Usman timeline (B-R18)

**🔵 Sannan**
- [ ] Step 15 / extension scenes if kept (B-S12)

**🟠 Moiz**
- [ ] VAR-S2-PD timeline + STK-S2-B; CRG-4 pack

## 📆 W10 30 Nov–6 Dec

> 🚩 GATE 8 Fri 4 Dec: FEATURE FREEZE

**🟢 Ruhan**
- [ ] Regression + performance

**🔵 Sannan**
- [ ] Debrief timeline UI (B-S5)

**🟠 Moiz**
- [ ] End states, safety failures, scoring weights (B-M15)

## 📆 W11–W14

- [ ] ⚪ Validation playthroughs with Part I checklist A–G (CRG-5 Wed 9 Dec)
- [ ] ⚪ Performance + full tests (Gates 10–11)
- [ ] ⚪ rc1 → rehearsal → v1.0 Sat 26 Dec
- [ ] ⚪ Clean-machine test, sign-off, SUBMIT Thu 31 Dec

## ❓ Decisions needed from Ma'am / clinicians

- [x] 1. Laboratory reference ranges, units and critical-value list — *Hospital laboratory*
- [x] 2. Antibiotic protocol: prophylaxis agent/dose/redose; appendicitis regimen; penicillin-allergy alternative (incl. cefazolin after anaphylaxis) — *Microbiology / surgeon*
- [x] 3. Consent/legal workflow: form, witness, age/guardian, mature minors, emergency treatment, family involvement — *Institution legal / surgeon*
- [x] 4. Fasting policy details (clear 2 h vs 1 h; GLP-1 and SGLT2 policy choice) — *Anaesthesia department*
- [x] 5. Local anaesthetic protocols (insulin, steroid cover, K acceptance 3.0–5.5 and INR limits as defaults) — *Anaesthesia department*
- [x] 6. Emergency escalation: early-warning tool, responders, sepsis tool — *Hospital*
- [x] 7. Equipment availability (MRCP, ERCP, CT, gastric ultrasound, capnography, warming) — *Hospital*
- [x] 8. Documentation: ward checklist, handover form, WHO version/additions, site marking — *Theatre governance*
- [x] 9. Blood-bank procedure (G&S/crossmatch, labelling) — *Transfusion lab*
- [x] 10. Patient identification policy (identifiers, band colours) — *Hospital*
- [x] 11. Transfer escort/monitoring rule — *Hospital*
- [x] 12. Post-operative/day-case discharge criteria — *Surgeon / anaesthetist*
- [x] 13. Choice of appendicitis score (AIR default vs AAS) and imaging pathway for high-score young patients — *Surgeon*
- [x] 14. Unit-specific complication rates for consent — *Surgeon*
- [x] 15. Realism of simulator design values (deterioration clocks, turnaround times) — *Surgeon + anaesthetist*
- [x] 16. *(added 09 Oct 2026)* Missing wristband: apply the band before or after verification? Walkthrough says after verification; Guide T01-4 says after a delay (ISS-0002) — *Surgeon / hospital*
- [x] 17. *(added 09 Oct 2026)* BP cuff cycle: 30–40 s (walkthrough) or 20 s (Guide)? (ISS-0001) — *Medical reviewer*

> Note (09 Oct 2026): the owner confirmed that the approval statement **closes items 1–15 above** and the two source conflicts (DT-034, DT-019). They are ticked; no further input is requested. The values in use are the walkthrough's own.g. the allergy-band colour) the agent picks a neutral placeholder and tells the owner.

> Plus walkthrough issues WT-I01…WT-I14 (see Change Report).