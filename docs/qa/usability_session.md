# Usability session (P3-QA-07)

At least five participants, one at a time, about 25 minutes each. Think-aloud: the participant says what they are looking for and what they expect to happen. The facilitator does not help unless the participant has been stuck for two minutes; that counts as an "assist".

**Build:** the release-candidate APK (write its version and SHA-256 below). **Laptop server:** running on the same Wi-Fi for voice (docs/setup/quest_laptop_cloud_demo.md). **Facilitator:** reads the script, times each task, and fills one findings row per problem seen.

| Session | Date | APK version / SHA-256 | Facilitator | Participants |
|---|---|---|---|---|
| | | | | P1 to P5 |

## Before each participant (2 minutes)

1. Fit the headset, set the seated or standing height, and check that the text is sharp.
2. Read: *"We are testing the app, not you. Please say out loud what you are looking for and what you expect. If you get stuck, say so."*
3. Note the participant's background (student, nurse, other) and whether they have used VR before. No names in this file: P1 to P5.

## Tasks

Each task comes from the P3 acceptance matrix (p3-16-qa-release.md, section 5) and the DC-14 journey. Record: done without help / done with an assist / not done, the time, and any words the participant used that show confusion.

| # | Task as read to the participant | Done when | What to watch |
|---|---|---|---|
| T1 | "Sign in and start a training case for the pre-operative check." | The briefing shows | The loading card appears and does not look frozen; the login and consent screens are understood |
| T2 | "Check who the patient is and whether they have allergies." | Identity and allergy are confirmed (by menu or voice) | Do they find the patient's window? Do they try voice first? |
| T3 | "Put the patient on the monitor and take a full set of observations." | SpO2, pulse, BP and temperature are on the monitor | Do they find the probe, the cuff and the "Start BP" button? Does "measuring..." make sense? |
| T4 | "Ask the nurse or the doctor something, using your voice." | A spoken request is understood and answered | The talk button, the microphone permission prompt, and the wait for the answer |
| T5 | "Take the patient to theatre and hand them over." | The handover is accepted and the results show | Do they find the blue ring and the "THEATRE HANDOVER" sign? Is the confirm-again step clear? |
| T6 | "Look at your results and tell me what you would do differently." | They explain one item from the debrief | Is the debrief readable and fair? |

## After each participant (3 minutes)

Ask, and note the answers in their own words:

1. What was the hardest part?
2. Was anything confusing about what to do next?
3. Did you feel unwell or uncomfortable at any point (motion, text, weight)?
4. On a scale of 1 to 5, how easy was the app to use? How realistic did the ward feel?

## Findings

One row per problem. Severity: **Critical** = stops the task or makes the participant unwell; **Major** = an assist was needed or the task took twice as long; **Minor** = noticed but did not slow them.

| ID | Task | Participants (e.g. P1, P3) | What happened | Severity | Fix (commit) or registered where | Status |
|---|---|---|---|---|---|---|
| U-01 | | | | | | |

## Summary for the release review (P3-QA-08)

| Task | Done unaided (of 5) | With an assist | Not done | Median time |
|---|---|---|---|---|
| T1 | | | | |
| T2 | | | | |
| T3 | | | | |
| T4 | | | | |
| T5 | | | | |
| T6 | | | | |

Open critical findings: **___** (the release needs zero, section 15 item 6).
