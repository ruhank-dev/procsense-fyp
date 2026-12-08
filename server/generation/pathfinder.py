"""The engine's proof that a composed case can be completed correctly, and the step list training guides the trainee through.

    result = pathfinder.solve(case, engine)     # engine: the command that runs procsense-sim, as a list
    result.rows      # the accepted actions in order (None when no correct run was found: the case must not be delivered)
    result.guide     # the same run as training shows it: no times, each long wait as its own "Let time pass" step, replayed at a trainee's pace
    result.note      # what the engine said

A candidate run is built from an approved correct run of the same operation (tools/golden/sc_paths.py does the substitutions), played and then replayed by the engine. It counts only when the engine reaches the
case's expected end with no critical and no major item and refuses nothing. Nothing here judges medicine: the engine's rules do.
"""
from __future__ import annotations

import copy
import json
import math
import subprocess
import sys
import tempfile
from dataclasses import dataclass
from pathlib import Path

from server.verification.runner import engine_environment

ROOT = Path(__file__).resolve().parents[2]
GOLDEN = ROOT / "tests" / "golden"
TEMPLATES = {"S1": ["VAR-S1-A", "VAR-S1-D"], "S2": ["VAR-S2-PC", "VAR-S2-F"]}
# from the first of these on, a run is about taking the patient to theatre: a case that does not go there ends before them
THEATRE_WORK = {"check_capacity", "consent_discussion", "use_emergency_route", "check_treatment_timing", "request_medication", "decide_ready"}
ENDING = {"redirected": ("redirect", "service"), "postponed": ("postpone", "reason"), "delayed": ("postpone", "reason")}
END_STATES = {"ready": "READY_SAFE", "postponed": "POSTPONED_APPROPRIATELY", "redirected": "REDIRECTED_APPROPRIATELY", "delayed": "SAFE_BUT_DELAYED"}
TIMEOUT = 60
STEP_SECONDS, QUIET_SECONDS = 12.0, 45.0   # a trainee takes about this long per step; the team answers its own items within it, and only a longer wait is written as a step


@dataclass
class Result:
    rows: list[dict] | None
    note: str
    guide: list[dict] | None = None


def _paths():
    sys.path.insert(0, str(ROOT / "tools" / "golden"))
    import sc_paths  # type: ignore
    return sc_paths


def package_of(case: dict) -> dict:
    return {"version": 1, "id": case["id"], "status": "GENERATED_PRACTICE_ONLY", "case": case}


def _run(engine: list[str], args: list[str]) -> subprocess.CompletedProcess:
    return subprocess.run(engine + args, cwd=ROOT, capture_output=True, text=True, encoding="utf-8", timeout=TIMEOUT, env=engine_environment())   # no secret reaches the engine; the image's .NET settings do


def play(engine: list[str], package_file: Path, rows: list[dict], folder: Path, content: Path, mode: str = "practice") -> tuple[dict, list[dict]]:
    """Plays the rows and has the engine verify the log: (verdict, log entries)."""
    (folder / "actions.json").write_text(json.dumps(rows), encoding="utf-8")
    done = _run(engine, ["run", "--scenario", str(package_file), "--seed", "42", "--actions", str(folder / "actions.json"), "--out", str(folder / "out.json"),
                         "--log", str(folder / "session.jsonl"), "--mode", mode, "--content", str(content), "--skip-integrity"])
    if done.returncode != 0:
        return {"result": "ERROR", "detail": (done.stderr or done.stdout)[-400:]}, []
    _run(engine, ["verify", "--log", str(folder / "session.jsonl"), "--out", str(folder / "verdict.json"), "--package", str(package_file), "--content", str(content), "--skip-integrity"])
    verdict = json.loads((folder / "verdict.json").read_text(encoding="utf-8"))
    log = [json.loads(line) for line in (folder / "session.jsonl").read_text(encoding="utf-8").splitlines()[1:] if line.startswith("{")]
    return verdict, log


def _deduped(case: dict) -> dict:
    """The case with one history item per topic, so the run asks each question once."""
    slim = copy.deepcopy(case)
    seen: set[str] = set()
    slim["history"] = [h for h in slim["history"] if not (h["topic"] in seen or seen.add(h["topic"]))]
    return slim


def candidate(case: dict, template: list[dict], diverted: bool, outcome: str, answers: dict) -> list[dict]:
    sc = _paths()
    rows = sc.substitute(_deduped(case), template, False, answers)
    scores = {r["test"] for r in case["results"]}
    if "STOP-BANG" in scores:
        for r in rows:
            if r["verb"] == "compute_score" and r.get("params", {}).get("score") == "stopbang":
                r["params"] = {**r["params"], **{k: "true" for k in ("snoring", "tired", "observed", "pressure", "bmi_over_35", "male" if case["identity"]["sex"] == "M" else "tired")}}
    for item in answers.get("#tick", []):   # a ward item this patient needs and the template's patient did not (the engine named it when it refused the signature)
        at = next((i for i, r in enumerate(rows) if r["verb"] == "sign_ward_checklist"), None)
        if at is not None:
            t = rows[at]["t"]
            rows[at:at] = [{"t": t, "verb": "prepare", "params": {"item": item, "detail": "recorded"}}, {"t": t, "verb": "tick_ward_item", "params": {"item": item}}]
    if not diverted:
        return rows
    cut = next((i for i, r in enumerate(rows) if r["verb"] in THEATRE_WORK), len(rows))
    rows = rows[:cut]
    reason = sc.correct_option(case)[:160]
    problem = case["problems"][0]["label"][:120]
    verb, key = ENDING[case["expected_end_state"]]
    t = rows[-1]["t"] if rows else 0.0
    tail = [{"verb": "escalate", "params": {"role": "senior", "s": "the patient has " + problem.lower(), "b": "found on the admission checks", "a": "it may change the plan", "r": "please review the patient"}},
            {"verb": "declare_outcome", "params": {"outcome": outcome, "reason": reason}}, {"verb": verb, "params": {key: reason}}, {"verb": "wait"}]
    for row in tail:
        t += 4.0
        rows.append({**row, "t": round(t, 1)})
    return rows


def guided(rows: list[dict]) -> list[dict]:
    """The run as the training guide can show it: the guide has no clock, so a wait the run relied on (a medicine being given, a team getting ready) becomes a step."""
    out = []
    for row, following in zip(rows, rows[1:] + [None]):
        out.append({k: v for k, v in row.items() if k != "t"})
        if following is not None and row["verb"] != "time_skip" and following["t"] - row["t"] > QUIET_SECONDS:
            out.append({"verb": "time_skip", "params": {"minutes": str(math.ceil((following["t"] - row["t"]) / 60))}})
    return out


def paced(rows: list[dict]) -> list[dict]:
    """The guided steps as a trainee follows them: STEP_SECONDS each."""
    t, out = 0.0, []
    for row in rows:
        out.append({**row, "t": round(t, 1)})
        t += float(row["params"]["minutes"]) * 60 + 1 if row["verb"] == "time_skip" else STEP_SECONDS
    return out


def judge(case: dict, verdict: dict, log: list[dict]) -> list[str]:
    """Why this run does not count (empty: it does)."""
    sc = _paths()
    why = []
    result = verdict.get("result")
    end = case["expected_end_state"]
    if result not in ("SUCCESS", "SUCCESS_WITH_DELAY") or (result == "SUCCESS_WITH_DELAY" and end != "delayed"):
        why.append(f"result {result} ({verdict.get('end_state')}) {verdict.get('detail', '')}".strip())
    elif verdict.get("end_state") != END_STATES[end]:
        why.append(f"ended {verdict.get('end_state')}, the case expects {end}")
    why += [f"item {b}" for b in sc.bad_items(verdict)]
    why += [f"refused {e['verb']}:{e.get('reject')}" for e in log if e.get("accepted") is False]
    return why


def unsafe_run_passes(case: dict, engine: list[str], content: Path = ROOT / "content") -> bool:
    """True when the engine lets a run that takes this patient on to theatre succeed with no critical item: for a patient who must not be operated on, that is a hole in the case."""
    sc = _paths()
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        package_file = folder / "case.package.json"
        package_file.write_text(json.dumps(package_of(case), indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
        for name in TEMPLATES[case["scenario"]]:
            template = json.loads((GOLDEN / f"{name}_correct.actions.json").read_text(encoding="utf-8"))
            verdict, _ = play(engine, package_file, candidate(case, template, False, "INVESTIGATE", {}), folder, content)
            if verdict.get("result") in ("SUCCESS", "SUCCESS_WITH_DELAY") and not any(i.startswith("critical.") for i in sc.bad_items(verdict)):
                return True
    return False


def credit_totals(case: dict, rows: list[dict], engine: list[str], content: Path = ROOT / "content") -> dict[str, int]:
    """The credits the accepted run earns in each mode: the baseline of the 100-point score for a case that is not in content/scoring/correct_path_credits.json."""
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        package_file = folder / "case.package.json"
        package_file.write_text(json.dumps(package_of(case), indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
        totals = {}
        for key, mode in (("credits", "practice"), ("assessment_credits", "assessment")):
            items = play(engine, package_file, rows, folder, content, mode)[0].get("facts", {}).get("items", [])
            totals[key] = sum(i["points"] for i in items if i.get("status") == "credit")
    return totals


def solve(case: dict, engine: list[str], content: Path = ROOT / "content", rounds: int = 6) -> Result:
    sc = _paths()
    ready = case["expected_end_state"] == "ready"
    shapes = [False] if ready else [True, False] if case["expected_end_state"] == "delayed" else [True]
    best = "no template"
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        package_file = folder / "case.package.json"
        package_file.write_text(json.dumps(package_of(case), indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
        for name in TEMPLATES[case["scenario"]]:
            template = json.loads((GOLDEN / f"{name}_correct.actions.json").read_text(encoding="utf-8"))
            for diverted in shapes:
                outcome, answers, extra_wait, escalations = "INVESTIGATE", {}, 0, []
                for _ in range(rounds):
                    rows = sc.repair(candidate(case, template, diverted, outcome, answers), extra_wait, escalations)
                    verdict, log = play(engine, package_file, rows, folder, content)
                    why = judge(case, verdict, log)
                    if not why:
                        steps = guided(rows)
                        again = judge(case, *play(engine, package_file, paced(steps), folder, content))
                        if not again:
                            return Result(rows, f"{verdict['result']} {verdict.get('end_state')}", steps)
                        best = f"{name}: the guided steps fail when followed: " + "; ".join(again[:5])
                        break
                    best = f"{name}: " + "; ".join(why[:5])
                    changed = False
                    expected = next((x.split(":", 1)[1] for e in log if e.get("verb") == "declare_outcome" for x in e.get("effects", []) if x.startswith("expected:")), outcome)
                    if expected != outcome:
                        outcome, changed = expected, True
                    if any(w.endswith("NOT_READY") for w in why) and extra_wait < 240:
                        extra_wait, changed = extra_wait + 60, True
                    for e in log:
                        if e.get("verb") == "document_treatment" and e.get("accepted") is False:
                            treatment = e.get("params", {}).get("treatment", "")
                            if treatment and treatment not in answers.get("#no_treatment", []):
                                answers.setdefault("#no_treatment", []).append(treatment)
                                changed = True
                        for effect in e.get("effects", []):
                            if effect.startswith("not_ticked:"):
                                for item in effect.split(":", 1)[1].split(","):
                                    if item not in answers.get("#tick", []):
                                        answers.setdefault("#tick", []).append(item)
                                        changed = True
                            if effect.startswith("contradiction:"):
                                item = effect.split(":", 1)[1]
                                given = e.get("params", {}).get("response", "")
                                options = [x for x in ("yes", "no", "na") if x != given and x != answers.get(item + "#tried", "")]
                                if options:
                                    answers[item + "#tried"], answers[item], changed = given, options[0], True
                    timeline = verdict.get("facts", {}).get("timeline", [])
                    for item in sc.bad_items(verdict):
                        if item.endswith("_not_escalated"):
                            words = item.split(".", 1)[1].replace("e_", "", 1).replace("_not_escalated", "").replace("_", " ")
                            at = next((sc.clock_seconds(x["time"]) for x in timeline if x.get("text") == item), None)
                            if at is not None and all(abs(at - 270 - when) > 1 for when, _ in escalations):
                                escalations.append((at - 270, words))
                                changed = True
                    if not changed:
                        break
    return Result(None, best)
