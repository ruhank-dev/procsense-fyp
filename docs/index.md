# ProcSense documentation index — read this first

This is the map of the repository for every reader that arrives without context: a new teammate, a project assistant, or an agent that reaches the project through a tool server. Read it before anything else, the way a repository's agent-rules file is read before its code. It says **where everything is**, **which file is the source of truth for what**, and **which rules apply to every change**. Detail lives in the linked files; this page only routes.

_Last reviewed 12 October 2026 (UTC). Hand-written; `tools/plans/check_planning_sync.py` fails CI if a top-level folder or file of `docs/` is missing from section 3, so the map cannot silently go stale._

## 1. What ProcSense is, in five lines

- A VR training simulator (Meta Quest 2/3, Unity 6) for pre-operative preparation: the trainee takes an invented patient from arrival to the WHO Time Out in two scenarios, S1 (planned gallbladder removal) and S2 (emergency appendix removal). Educational only; not a medical device. All patients are invented.
- A deterministic C# engine (`src/ProcSense.Core`) decides every state change and every score. Content is data (`content/`), built by Python tools (`tools/`) and traced to sources (`docs/research/`).
- AI is planned in stages and is never the decider: rules decide, AI interprets and phrases, and nothing unchecked reaches a trainee ([ADR-0005](decisions/ADR-0005-ai-boundaries-and-staging.md)).
- The AI work covers 68 AI features, dataset-driven live scenario generation, trainee personalisation and a 24-phase roadmap. It was specified on 12 October 2026 and built since; what is built, gated off or waiting for an outside actor is in [architecture/feature_implementation_matrix.md](architecture/feature_implementation_matrix.md); start at [architecture/README.md](architecture/README.md).
- Remote: https://github.com/ruhank-dev/procsense-fyp, branch `main`. Teammates push straight to `main` after `task ci` (no pull requests).

## 2. Start here: "I want to know…"

| Question | Open |
|---|---|
| What is the whole project, right now, in one page? | [context/ProcSense_Current_State.md](context/ProcSense_Current_State.md) (architecture, model roles, spoken orders, gates, status, conventions, what remains) |
| What is built, and what is only planned? | [ai-roadmap-status.md](ai-roadmap-status.md) (AI), [plans/milestones.md](plans/milestones.md) (every step, ticked when approved) |
| What is outstanding, blocked or postponed? | [deferred-tasks.md](deferred-tasks.md) (register DT-001 onward) |
| Why was something decided? | [decisions/](decisions/) (ADR-0001 to ADR-0028) and the decision log in [context/ProcSense_Change_Report.md](context/ProcSense_Change_Report.md) section G |
| What do I do next, step by step? | [plans/README.md](plans/README.md), then the phase's `README.md` and `steps/` files |
| What does the AI part look like end to end? | [architecture/README.md](architecture/README.md), then [architecture/ai_scenario_generation_architecture.md](architecture/ai_scenario_generation_architecture.md) |
| What is the plan for one specific feature? | `plans/features/<ID>.md` (A1 to E65, A66, D67, D68, E69); list in [architecture/feature_registry.md](architecture/feature_registry.md); coverage in [architecture/feature_coverage_audit.md](architecture/feature_coverage_audit.md) |
| What are the live generation stages? | [architecture/live_generation_spec.md](architecture/live_generation_spec.md); diagrams in `architecture/flows/` (start with `00-live-pipeline.json`) |
| Which model, dataset or licence may I use? | [architecture/model_technology_register.md](architecture/model_technology_register.md), [architecture/dataset_feature_matrix.md](architecture/dataset_feature_matrix.md), [research/licence_provenance_register.md](research/licence_provenance_register.md) |
| How do I reproduce the current Unity environment from a clone (software, packages, assets, restore script, builds)? | [new_unity_environment.md](new_unity_environment.md), [qa/unity_environment_validation.md](qa/unity_environment_validation.md), [collaborator_setup_message.md](collaborator_setup_message.md) |
| Which 3D/texture/sky asset may I use, and where did it come from? | [research/asset_sources_and_licenses.md](research/asset_sources_and_licenses.md), [assets/EXTERIOR_ASSET_SOURCES.md](assets/EXTERIOR_ASSET_SOURCES.md) |
| What did we learn from the SpeedTutor Unity channel, and what is still unread? | [research/speedtutor_unity_masterguide.md](research/speedtutor_unity_masterguide.md), [research/speedtutor_video_inventory.csv](research/speedtutor_video_inventory.csv) |
| What remains to make the final game, in which order, and who does it? | [plans/p3/P3_FINAL_GAME_INTEGRATION_ROADMAP.md](plans/p3/P3_FINAL_GAME_INTEGRATION_ROADMAP.md) (P3: audit, 17 plans, 170 tasks, owner decisions D1-D7), [plans/p3/p3-task-index.md](plans/p3/p3-task-index.md) (generated order) |
| Why is the Quest slow, and why are the sun shafts and dust missing on it? | [qa/quest2_performance_analysis.md](qa/quest2_performance_analysis.md), [qa/quest2_missing_light_effects.md](qa/quest2_missing_light_effects.md), [qa/quest2_optimization_options.md](qa/quest2_optimization_options.md), [qa/quest2_sannan_benchmark_guide.md](qa/quest2_sannan_benchmark_guide.md), [qa/quest2_optimisation_round2.md](qa/quest2_optimisation_round2.md), [qa/quest2_render_config_audit.md](qa/quest2_render_config_audit.md), [qa/quest2_emulator_feasibility.md](qa/quest2_emulator_feasibility.md), [qa/quest2_texture_overrides.md](qa/quest2_texture_overrides.md) |
| Where is the visual-quality overhaul (audit, register, before/after)? | [qa/visual_audit_2026-11-02.md](qa/visual_audit_2026-11-02.md), [qa/visual_qa_register.md](qa/visual_qa_register.md) |
| Where does a clinical number come from? | [research/source_register.csv](research/source_register.csv) (one row per value, `SR-xxxx`); open medical conflicts in [research/issues.md](research/issues.md) |
| What is still waiting for a clinician? | [research/clinician_signoff.md](research/clinician_signoff.md) (research items; not a gate since 12 Oct 2026) |
| How do I run, test and push? | [../CONTRIBUTING.md](../CONTRIBUTING.md), [TEAM_GIT_WORKFLOW.md](TEAM_GIT_WORKFLOW.md), [CI.md](CI.md) |

## 3. Map of `docs/`

| Path | What it holds | Authoritative for |
|---|---|---|
| [index.md](index.md) | This page | Where things are |
| [architecture/](architecture/README.md) | The AI and live-generation planning set: canonical `procsense_full_pipeline.json`, 67 feature plans, registry, live generation spec, dataset matrix, model register, roadmap, coverage audit, Synverk flows (`flows/`), Mermaid and Cytoscape exports, integration and testing plans, JSON guide | Anything about AI features, generation, personalisation, hardware, the roadmap phases PH-01 to PH-24 |
| [plans/](plans/README.md) | Tiers `p0/ p1/ p2/` (and `p3/`: the final game integration plans with task tables, 7 Nov 2026) → phases → step files (What, Why, How, Verification, Files, Dependencies, Common issues); `milestones.md` is generated; [execution-queue.md](plans/execution-queue.md) lists every step and register item still open with its owner, next action and test (generated); [task-reconciliation.md](plans/task-reconciliation.md) states the status of every step (278 on 20 Oct 2026); [working-model.md](plans/working-model.md), [archive/](plans/archive/README.md) (archived reviews and the list of retired plans) | What to build, in what order, with what acceptance |
| [testing/](testing/SANNAN_EXTERNAL_TESTING.md) | The single source of truth for every test, hardware check and acceptance that needs Sannan or another outside actor (headset checks, Unity/3D/VR groups, people, accounts, permissions, the owner), generated from `external_testing.json`; result files in `results/` | What is still to be run outside the engineering desk, how, and what passes it |
| [assets/](assets/) | Sources and licences of the exterior city, sky and street assets | Where an outdoor asset came from |
| [qa/](qa/) | Visual audit of 2 Nov 2026, ChatGPT review register (`visual_qa_register.json` and `.md`), before and after captures; Unity environment validation; Quest 2 performance analysis, missing light effects, optimisation options, Sannan's benchmark guide, results and comparison tables (`quest2_performance_results.md`) and the generated static render workload per view (`quest2_static_render_stats.md`) (7 Nov 2026) | What was changed in the visual overhaul and what the strict review still rejects |
| [decisions/](decisions/) | Architecture decision records ADR-0001 to ADR-0033 | Why a rule or design was chosen |
| [research/](research/README.md) | Proof of truth: source register, dataset register and cards (`datasets/`), licence and provenance register, research log, issues, clinician questions, review packs, glossary and teaching-script checks, equipment sheets (`equipment/`), behaviour and physiology notes (`behaviour/`, `physio-plots/`), quoted official sources (`official_quotes/`) | Every clinical value, dataset, licence and web source |
| [context/](context/) | The original Master Plan, Implementation Guide, Medical Walkthrough v5.1 and Data Source Inventory (format-only copies; bodies never edited), `CONVERSION_REPORT.md`, and the two living files `ProcSense_Change_Report.md` (decision log) and `ProcSense_Team_Board.md` | Original requirements and the history of decisions |
| [report/](report/ai-eval.md) | `ai-eval.md`, generated by `tools/eval/collect_ai.py` from the result files in `reports/ai/`: what each AI feature measured, on which model, with the limit of each measure | What the AI evaluations showed (never hand-typed) |
| [PROCSENSE_COMPLETE_AUDIT_AND_IMPROVEMENT_PLAN.md](PROCSENSE_COMPLETE_AUDIT_AND_IMPROVEMENT_PLAN.md) | Audit of 30 Nov 2026: latest team branch, what exists versus what is claimed, why the experience feels lifeless, Gemma 4 31B provider research, proposed redesign and roadmap (first pass; section 9 lists what is not done) | The state of the team branches and the experience-overhaul proposal |
| [deferred-tasks.md](deferred-tasks.md) | Register of postponed, outstanding and blocked work (status: Pending, In progress, Completed, Blocked) | What is still open and what it waits for |
| [SERVER_ATTEMPT_IN_PROGRESS.md](SERVER_ATTEMPT_IN_PROGRESS.md) | The 08–09 Dec 2026 interactive-simulation work kept on branch `server-attempt-in-progress`, left out of the demo: what is in it, what is open, how to resume | Resuming that work; why it is not on `main` |
| [ai-roadmap-status.md](ai-roadmap-status.md) | Short audit of what is AI, what is rules, what is built; points to `architecture/` | The short answer on AI status |
| [CI.md](CI.md) | Every CI check, what it guards, the command to run it | What CI enforces |
| [USER_GUIDE.md](USER_GUIDE.md) | Short guide for trainees and teachers: starting, controls, the case flow, end states, debrief, practice and assessment | How to use the app |
| [RELEASE.md](RELEASE.md) | The release checklist for a Quest APK: variants (Dev, Demo, Study), builds with checksums, the headset performance gate, tags and the release table | How a release is built and recorded |
| [release/](release/v1.0.md) | One page per release: `v1.0.md` holds the P0 pre-release checks, the clean-machine rebuild sheet (EXP-REL-1), the ten headset runs (EXP-REL-2) and the draft release notes | What a given release needs and what proved it |
| [ATTRIBUTIONS.md](ATTRIBUTIONS.md) | Credits and sources, generated from the registers (`task attributions`) | Who and what is credited |
| [new_unity_environment.md](new_unity_environment.md) | The authoritative guide to reproduce the Unity environment from a clone: software, packages, every external asset (generated from `tools/setup/asset_manifest.json`), restore script, builds, troubleshooting | How a new collaborator gets the same environment |
| [collaborator_setup_message.md](collaborator_setup_message.md) | The WhatsApp message for Sannan and Moiz with the exact steps | Nothing (convenience copy of the guide) |
| [TEAM_GIT_WORKFLOW.md](TEAM_GIT_WORKFLOW.md) | Branch, merge, `task ci`, direct push to `main` | Team git practice |
| [agent_context/](agent_context/shared.md) | Shared agent context and agent registry | Short state, rules and the dynamic agent policy for parallel work |
| [FINAL_QUEST_P3_VERIFICATION.md](FINAL_QUEST_P3_VERIFICATION.md) | Final Quest and P3 verification report | Audit findings, fixes, evidence level, remaining headset tests |
| [ISSUES-for-Sannan-2dec.md](ISSUES-for-Sannan-2dec.md) | Open issues after the Quest test of 2 Dec 2026 (voice, monitor values, others), handed to Sannan | What is still broken on the headset and the evidence for each issue |
| [audit/](audit/graphics_matrix.md) | Quest graphics and P3 verification matrices | Evidence per requirement (feeds FINAL_QUEST_P3_VERIFICATION.md); P3 matrix refreshed 15 Nov (P3-QA-01) |
| [plans/p3/interaction-matrix.md](plans/p3/interaction-matrix.md) | Interaction coverage matrix per verb (generated, P3-INT-01) | `tools/plans/interaction_matrix.py --check`; catalogue `content/ui/interactions.json` (P3-CTX-01) |
| [team/](team/) | Ready-to-send messages for teammates | Nothing (convenience copies) |
| [setup/](setup/quest_laptop_cloud_demo.md) | Setup guide for the network-connected demonstration: standalone Quest 2 APK, laptop running the ProcSense server, Ollama Cloud (credentials, firewall, LAN address, USB fallback, failures) | How a teammate goes from a fresh clone to a voice reply on the headset (target procedure of p3-18; steps marked where they still need a task) |

## 4. Map of the code and content

| Path | What it holds | Notes |
|---|---|---|
| `src/ProcSense.Core` | Deterministic engine: session, subsystems, clock, physiology, events, scoring, difficulty, AI context and grounding validator | C# netstandard2.1, no Unity; determinism rules enforced by `tools/ci/repo_checks.py` |
| `src/ProcSense.Cli` | Headless runner: `run`, `replay`, `report`, `next-case`, `record-session`, `golden` | Plays a case without Unity |
| `tests/` | xUnit tests (`ProcSense.Core.Tests`), golden runs (`golden/`), shared vectors (`vectors/`), fixtures and sample scripts | |
| `content/` | The medical content package the engine reads (bands, tables, 53 case files, events, scoring, imaging library, AI lexicon and intents); `manifest.json` carries content hashes | Built by `tools/content/*.py`; every clinical value has a row in `research/source_register.csv` |
| `tools/` | Python tools managed with `uv`: content builders (each with `--check`), `composer/` (Stage B validator), `data/` (dataset fetch and extract), `golden/`, `physio/`, `ci/` (repo checks, `run_all.py`), `plans/` (planning validators and generators) | Run with `uv run --project tools <script>` |
| `server/` | `validation/` holds the Python grounding validator; the FastAPI backend and AI gateway are planned | See `architecture/architecture_integration_plan.md` |
| `unity/` | Unity 6 VR project (bridge, action emitters, views) | Not changed by the planning work |
| `.github/` | CI, release and main-guard workflows, Dependabot | |
| `Taskfile.yml` | `task setup`, `task ci`, `task check`, `task plans-check`, `task plans-index`, content and data tasks | |

## 5. Source of truth per topic (when two files disagree)

| Topic | The file that wins |
|---|---|
| AI features, generation stages, models, datasets, phases, rules | `architecture/procsense_full_pipeline.json` (everything else in `architecture/` is generated from it or must agree with it) |
| What steps exist and which are approved | The step files in `plans/`; `plans/milestones.md` is generated from them |
| Whether a task is open | `deferred-tasks.md` |
| A clinical value | `research/source_register.csv`, then the verified source it cites, never memory or the book alone |
| A dataset's licence | `research/dataset_register.csv` and `research/licence_provenance_register.md` |
| A decision and its reason | The ADR, else the Change Report decision log (previous decision, new decision, reason) |
| Simulation behaviour | `src/ProcSense.Core` and its tests (code is ground truth for what exists) |

## 6. Rules that apply to every change

These are the shared copies of the project rules. The owner's local rule files are not in the repository, so everything the team needs is here or in [CONTRIBUTING.md](../CONTRIBUTING.md).

1. **Planning-only tasks stay planning-only.** When a task is planning or documentation, write documents, registers, schemas and the small checkers that keep them consistent; do not implement features, train models, install or deploy services, or change Unity.
2. **Rules decide, AI phrases** ([ADR-0005](decisions/ADR-0005-ai-boundaries-and-staging.md), [ADR-0008](decisions/ADR-0008-live-generation-and-planning-policies.md)): state, critical scoring and action acceptance are deterministic; no AI output reaches a trainee unchecked; live sessions never retrain.
3. **Never claim something exists unless it was verified** in code, tests or files. Label planned work as planned; never mark planned work implemented. Unconfirmed items are recorded as such, not invented.
4. **No invented clinical facts or sources.** Every clinical value has a source row; research is logged with URL, access date, finding and certainty ([research/research_log.md](research/research_log.md)); licences are read and recorded, not assumed.
5. **Generated scenario content is labelled synthetic practice material**, never used for assessment, and never mixed up with real data. Invented patients only.
6. **No tool or co-author attribution** in commits or tracked files (enforced by `repo_checks.py`).
7. **Times are UTC**, shown as 12-hour with "UTC".
8. **Git:** commit only when the owner confirms; propose the commit message and the commands; no force-push, no history rewrite, no deleting others' work; teammates push directly to `main` after `task ci`.
9. **Use `uv` for Python.** Python scripts are run with `uv run --project tools …`.
10. **Keep the documents in sync.** After any decision or change, update every file that mentions it. The checklist for AI, generation, personalisation, dataset, model, hardware and roadmap changes is at the bottom of [architecture/README.md](architecture/README.md); for everything else update `deferred-tasks.md`, the plan step, `context/ProcSense_Change_Report.md` and `previous_prompt.md`. A passing validator is not proof that every document was updated.

## 7. Commands

| Command | Does |
|---|---|
| `task setup` | One-time clone setup, installs the pre-push hook |
| `task ci` (or `python tools/ci/run_all.py [--quick]`) | Everything CI runs; green locally means green on GitHub |
| `uv run --project tools tools/ci/repo_checks.py` | Project rules: determinism, hygiene, links, registers, prompt history, steps, attribution |
| `uv run --project tools tools/plans/validate_pipeline.py` | Validate the canonical pipeline JSON (plans, traceability, honesty) |
| `uv run --project tools tools/plans/pipeline_docs.py [--check]` | Regenerate (or check) the registry, feature plans, audit, spec, matrix, model register, roadmap and diagrams |
| `uv run --project tools tools/plans/check_planning_sync.py` | Check that plans, exports, step files, cited ids, registers and this index agree |
| `uv run --project tools tools/plans/milestones.py [--check]` | Rebuild (or check) `plans/milestones.md` |

## 8. Outside the repository

- **Task board:** a Synverk project named ProcSense (key PROC). On 12 October 2026 it was filled with one unassigned card per plan step (PROC-1 to PROC-263: Backlog 151, Ready 25, In progress 1, Human review 86), not the deferred-task items. Approved steps wait in Human review because only a person can move a card to Done. The repository, not the board, is the source of truth.
- **Local-only files** (git-ignored by the owner's decision): the owner's rule files and the session memory log. Anything the team must know is kept in tracked files such as this one.

## 9. Keeping this index current

Add a row to section 3 whenever a file or folder is added to `docs/`, and to section 4 whenever a top-level code folder is added. Update section 2 if a new kind of question appears. The sync checker enforces section 3.
