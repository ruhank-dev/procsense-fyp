# Release readiness review (P3-QA-08)

The owner checks each item of section 15 of [p3-16-qa-release.md](../plans/p3/p3-16-qa-release.md) against the evidence, then records one decision at the bottom. Prepared 7 Dec 2026 on branch `sannan47/p3-final-polish`; the "Now" column is what the branch shows, not a decision.

| # | Criterion (section 15) | Evidence to look at | Now | Owner's check |
|---|---|---|---|---|
| 1 | All P3 tasks Done or explicitly deferred by the owner | [p3-task-index.md](../plans/p3/p3-task-index.md): 206 Done, 4 In progress, 10 Planned before this branch | This branch builds MNU-06 (loading card), INT-08 (visible handover), API-04 / NET-09 (superseded answers dropped silently), part of INT-07 (five more bedside items). Still open: AST-01, AST-05, SCN-12, INT-02, ANI-07, QA-03, QA-05, QA-07. Each needs Done or a written deferral | |
| 2 | CI green on the release commit | `task ci` output and the GitHub Actions run for the release commit | Run before the push | |
| 3 | Eight golden playthroughs green | PlayMode tests of P3-QA-02 in `artifacts/unity/PlayMode.xml` | See the Unity test run of the release commit | |
| 4 | DC-13 shows the agreed frame rate in the measured views | `docs/testing/results/DC-13.md` | 72 FPS checked on the Quest 3 with OVR Metrics (owner, 3 Dec), but the result file was not written | |
| 5 | DC-14 passed | `docs/testing/results/DC-14.md` | Not run yet; the headset is with Sannan from 7 Dec | |
| 6 | No open critical usability finding | [usability_session.md](usability_session.md) | Session not run yet | |
| 7 | Licences complete | `task attributions` output and the asset manifest | Run before the decision | |
| 8 | Clinical status unchanged and stated honestly | README and `docs/context/ProcSense_Current_State.md` | Neither says "owner-attested, not clinician validated" in those words yet: add it or point to where it is stated | |

## Known limits to state in the release notes

- Voice needs the laptop server on the same Wi-Fi and the microphone permission. If the permission is refused, the talk button says how to allow it.
- The staff "hand item" and "write on clipboard" animations (ANI-07) have no keyframed clips yet; list on the headset which staff actions do play.
- The fresh-clone rehearsal (QA-03) and the room captures (QA-05) are recorded in [fresh_clone_rehearsal.md](fresh_clone_rehearsal.md).

## Decision

| Date | Decision (release / release with listed limits / do not release) | Release commit | APK SHA-256 | Owner |
|---|---|---|---|---|
| | | | | |
