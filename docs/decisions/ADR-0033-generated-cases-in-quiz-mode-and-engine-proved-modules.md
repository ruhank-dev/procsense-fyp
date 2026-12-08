# ADR-0033 — Generated cases play in both modes; each is composed from approved modules and proved by the engine

**Date:** 08 December 2026 · **Status:** Accepted (08 December 2026, project owner's integration request) · **Related:** ADR-0032 (P3-SCN-07 on this point is superseded), ADR-0005, ADR-0008

## Context
The generator could only retell 5 stories: a composed case could use the discovery rules of one source case only. Quiz mode refused generated cases, so the personalised cases the product is for never reached an assessment. The owner asked for genuinely different cases in both Instruction and Quiz modes.

## Decision
1. A case is composed from a base case plus 1 to 3 problem modules (`server/generation/modules.json`), each copied from an approved case file. No new clinical value or rule is written.
2. A composed case is delivered only after the engine plays a run that reaches the case's expected end with no critical or major item and no refused action (`server/generation/pathfinder.py`). That run is also the Instruction mode step list.
3. `GENERATED_PRACTICE_ONLY` may be played in Practice and Assessment. The name of the status is kept (it is sealed into existing packages); it now means "composed by the generator, never part of the approved case set".
4. In every case, generated or authored: reaching the incision when the case's approved answer is "postponed" or "redirected" is a safety failure (`critical.proceeded_against_case_decision`).
5. The score out of 100 of a generated case is measured against the credits of that proved run, carried in the package (`quality.proof`).
6. The service accepts an assessment only for a package it generated as an assessment case (no step list); generation is limited per person per hour.

## Alternatives
- Free text from a language model as the case: cannot be scored or proved by the engine (ADR-0005).
- Keep quiz authored-only: does not meet the owner's request.

## Consequences
Quiz results now include cases no clinician has read as a whole; their parts are approved, their combination is checked only by rules. Debriefs and records must keep showing that a case was generated. "Delayed" cases are not covered by rule 4, because going ahead after the delay can be correct.

## Revisit if
A clinician reports a clinically incoherent combination, or quiz scores are to be used for certification.
