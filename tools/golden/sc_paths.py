"""Correct-path golden runs for the scenario-card cases that had none (SC-1 to SC-20), so training can guide a trainee through them one button at a time (Quest QA, 28 Nov 2026).

    uv run --project tools tools/golden/sc_paths.py            # build, check with the engine, write tests/golden/SC-<n>_correct_p1.actions.json for each case that passes
    uv run --project tools tools/golden/sc_paths.py --dry      # build and check only

Each run follows the shape of the existing scenario-card runs (SC-21 to SC-32, hand-authored) and takes everything case-specific from the case file: the decision's reason, the
end (postpone, redirect), the examination regions, the ASA grade, the tests, the allergy answer. The engine is the judge: a run is written only when the engine plays it to a SUCCESS
(or SUCCESS_WITH_DELAY for a case whose expected end is "delayed") with no critical and no major item. In practice mode the engine names the expected decision after a declaration
("expected:X"), which is how the declared outcome is chosen. Not clinically reviewed: like every golden run, the engine's rules are what it proves.
"""
from __future__ import annotations

import json
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
GOLDEN = ROOT / "tests" / "golden"
CASES = ROOT / "content" / "case_files"
CLI = ["dotnet", "run", "--no-build", "--project", "src/ProcSense.Cli", "--"]

IDENTITY = ["introduce_self", "ask_identity", "read_wristband", "open_notes", "confirm_identity", "ask_allergies", "ask_allergy_reaction", "ask_reason_for_admission", "ask_responsible_adult"]


def case(cid: str) -> dict:
    return json.loads((CASES / f"{cid}.json").read_text(encoding="utf-8"))


def correct_option(c: dict) -> str:
    decisions = c.get("decisions") or []
    if isinstance(decisions, dict):
        decisions = [decisions]
    for d in decisions:
        for o in d.get("options", []):
            if o.get("correct"):
                return o["text"]
    return c.get("walkthrough_label", "")


def timed(rows: list[dict], gap: float = 4.0) -> list[dict]:
    t, out = 0.0, []
    for r in rows:
        r = dict(r)
        r["t"] = round(t, 1)
        out.append(r)
        t += (float(r["params"]["minutes"]) * 60 + 1) if r["verb"] == "time_skip" else gap
    return out


def play(cid: str, rows: list[dict]) -> tuple[dict, list[dict]]:
    """Plays the rows in practice mode and scores them; returns the verdict and the log entries."""
    with tempfile.TemporaryDirectory() as tmp:
        tmp = Path(tmp)
        (tmp / "a.json").write_text(json.dumps(rows), encoding="utf-8")
        run = subprocess.run(CLI + ["run", "--case", cid, "--seed", "42", "--actions", str(tmp / "a.json"), "--out", str(tmp / "o.json"), "--log", str(tmp / "s.jsonl"),
                                    "--mode", "practice"], cwd=ROOT, capture_output=True, text=True, encoding="utf-8")
        if run.returncode != 0:
            return {"result": "ERROR", "detail": run.stderr[-300:] or run.stdout[-300:]}, []
        subprocess.run(CLI + ["verify", "--log", str(tmp / "s.jsonl"), "--out", str(tmp / "v.json")], cwd=ROOT, capture_output=True, text=True, encoding="utf-8")
        verdict = json.loads((tmp / "v.json").read_text(encoding="utf-8"))
        log = [json.loads(l) for l in (tmp / "s.jsonl").read_text(encoding="utf-8").splitlines() if l.strip().startswith("{") and '"verb"' in l]
        return verdict, log


def bad_items(verdict: dict) -> list[str]:
    return [i["id"] for i in verdict.get("facts", {}).get("items", []) if i.get("severity") in ("critical", "major")]


def short_run(cid: str, c: dict, outcome: str, escalate: bool) -> list[dict]:
    reason = correct_option(c)[:160]
    rows = [{"verb": v} for v in IDENTITY]
    if escalate:
        rows.append({"verb": "escalate", "params": {"role": "senior", "s": "the patient " + c.get("walkthrough_label", "").split(" - ")[-1].lower()[:120],
                                                     "b": "findings on the admission checks", "a": "it may change the pathway", "r": "please review the patient"}})
    rows.append({"verb": "time_skip", "params": {"minutes": "60"}})
    rows.append({"verb": "declare_outcome", "params": {"outcome": outcome, "reason": reason}})
    end = c["expected_end_state"]
    rows.append({"verb": "redirect", "params": {"service": reason}} if end == "redirected" else {"verb": "postpone", "params": {"reason": reason}})
    rows.append({"verb": "wait"})
    return timed(rows)


def solve_short(cid: str) -> tuple[list[dict] | None, str]:
    c = case(cid)
    outcome, escalate = "INVESTIGATE", False
    for _ in range(4):
        rows = short_run(cid, c, outcome, escalate)
        verdict, log = play(cid, rows)
        declared = next((e for e in log if e.get("verb") == "declare_outcome"), None)
        expected = next((x.split(":", 1)[1] for x in (declared or {}).get("effects", []) if x.startswith("expected:")), outcome)
        bad = bad_items(verdict)
        ok_result = verdict.get("result") in ("SUCCESS", "SUCCESS_WITH_DELAY") and (verdict.get("result") == "SUCCESS" or c["expected_end_state"] == "delayed")
        if expected == outcome and ok_result and not bad:
            return rows, f"{verdict['result']} {verdict.get('end_state')}"
        if expected != outcome:
            outcome = expected
        elif not escalate and any("escalat" in b or "senior" in b for b in bad):
            escalate = True
        else:
            return None, f"{verdict.get('result')} {verdict.get('end_state')} bad={bad} {verdict.get('detail', '')}"
    return None, "no solution"


INVESTIGATIONS = json.loads((ROOT / "content" / "investigations" / "investigations.json").read_text(encoding="utf-8"))["tests"]
TEST_VERBS = {"order_investigation", "take_sample", "perform_bedside_test", "view_result"}
EXAM_VERBS = {"examine", "murphy_test", "airway_check"}


def tests_for(c: dict) -> list[dict]:
    """The case's tests (its result names) as the investigation catalogue's tests, once each, in the case's order."""
    out = []
    for r in c.get("results", []):
        name = r.get("test", "")
        t = next((t for t in INVESTIGATIONS if name in t.get("analytes", []) or name.lower() == t["label"].lower() or name.lower() == t["id"]), None)
        if t and t not in out:
            out.append(t)
    return out


TRANSFER = {"mode": "trolley", "escort": "porter,nurse,doctor", "monitoring": "full", "oxygen": "true", "accompany": "false"}
CALL_VERBS = {"answer_phone", "confirm_patient_on_call", "read_back", "acknowledge_result"}
MONTHS = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"]


def imaging_rows(tests: list[dict]) -> list[dict]:
    """Imaging goes with the patient to the scan room, so it is ordered (with the transfer) once the bedside work is done; a second scan waits for the patient to come back."""
    rows = []
    for t in [t for t in tests if t["kind"] == "imaging"]:
        if rows:
            rows.append({"verb": "time_skip", "params": {"minutes": "90"}})
        rows.append({"verb": "order_investigation", "params": {"test": t["id"], **TRANSFER}})
    return rows


CRITICAL = json.loads((ROOT / "content" / "investigations" / "critical.json").read_text(encoding="utf-8"))


def critical_values(c: dict) -> dict[str, list[tuple[str, str]]]:
    """The values the laboratory phones, per test, by the engine's own rules (content/investigations/critical.json), not by the case's flags."""
    facts = set(c.get("facts", []) or [])
    alias = {name: analyte for analyte, names in CRITICAL["aliases"].items() for name in names}
    out: dict[str, list[tuple[str, str]]] = {}
    for r in c.get("results", []):
        analyte = alias.get(r.get("test", ""))
        try:
            value = float(r.get("value", ""))
        except ValueError:
            continue
        if analyte is None:
            continue
        for rule in CRITICAL["rules"]:
            if rule["analyte"] != analyte or rule["direction"] == "fall":
                continue
            cond = rule.get("condition", "always")
            if cond == "no_known_kidney_failure" and "known_kidney_failure" in facts or cond == "on_warfarin" and "on_warfarin" not in facts or cond == "not_on_warfarin" and "on_warfarin" in facts:
                continue
            hit = (value >= rule["value"] if rule["inclusive"] else value > rule["value"]) if rule["direction"] == "high" else (value <= rule["value"] if rule["inclusive"] else value < rule["value"])
            if hit:
                test = next((t for t in tests_for({"results": [r]})), None)
                if test:
                    out.setdefault(test["id"], [])
                    if (analyte, r["value"]) not in out[test["id"]]:
                        out[test["id"]].append((analyte, r["value"]))
                break
    return out


def call_rows(c: dict) -> list[dict]:
    """The laboratory's phone call for each critical result, in the order the results come back: answer, confirm the patient, read the values back, acknowledge with an action and a note."""
    crit = critical_values(c)
    if not crit:
        return []
    ident = c["identity"]
    y, m, d = (int(x) for x in ident["dob"].split("-"))
    minutes = {t["id"]: t.get("minutes", {}).get("max", 0) for t in INVESTIGATIONS}
    rows = []
    for test in sorted(crit, key=lambda t: minutes.get(t, 0)):
        values = ",".join(f"{a}={v}" for a, v in crit[test])
        t = {"id": test}
        rows += [{"verb": "answer_phone"},
                 {"verb": "confirm_patient_on_call", "params": {"name": ident["full_name"], "dob": f"{d} {MONTHS[m - 1]} {y}"}},
                 {"verb": "read_back", "params": {"values": values}},
                 {"verb": "acknowledge_result", "params": {"test": t["id"], "action": "escalate_senior", "note": f"{values} phoned by the laboratory; senior surgeon and anaesthetist told"}}]
    return rows


def test_rows(tests: list[dict]) -> tuple[list[dict], list[dict]]:
    order, view = [], []
    for t in tests:
        if t["kind"] == "imaging":
            view.append({"verb": "view_result", "params": {"test": t["id"]}})
            continue
        order.append({"verb": "order_investigation", "params": {"test": t["id"]}})
        if t["kind"] == "blood":
            order.append({"verb": "take_sample", "params": {"test": t["id"], "tube": t["tube"]}})
        elif t["kind"] == "bedside":
            order.append({"verb": "perform_bedside_test", "params": {"test": t["id"]}})
        view.append({"verb": "view_result", "params": {"test": t["id"]}})
    return order, view


def exam_rows(c: dict) -> list[dict]:
    rows = []
    keys = [k for x in sorted(c.get("examination", []), key=lambda x: 1 if x.get("painful") else 0) for k in x.get("disclose_on", [])]
    for k in keys:
        if k == "examine:murphy":
            continue
        if k.startswith("examine:"):
            rows.append({"verb": "examine", "params": {"region": k.split(":", 1)[1]}})
    if "examine:murphy" in keys:
        rows.append({"verb": "murphy_test"})
    for k in keys:
        if k.startswith("airway_check:"):
            rows.append({"verb": "airway_check", "params": {"item": k.split(":", 1)[1]}})
    return rows


def full_templates() -> list[tuple[str, list[dict]]]:
    out = []
    for p in sorted(GOLDEN.glob("*_correct*.actions.json")):
        name = p.name.split("_correct")[0]
        if name.startswith("skeleton") or "_submit" in p.name or not (CASES / f"{name}.json").exists():
            continue
        tc = case(name)
        if tc.get("scenario") == "S2" and tc.get("expected_end_state") == "ready":
            out.append((p.name, json.loads(p.read_text(encoding="utf-8"))))
    return out


def substitute(c: dict, template: list[dict], drop_escalations: bool, answers: dict | None = None) -> list[dict]:
    answers = answers or {}
    topics = [h["topic"] for h in c.get("history", [])]
    order, view = test_rows(tests_for(c))
    imaging = imaging_rows(tests_for(c))
    calls = call_rows(c)
    placed_imaging = placed_calls = False
    exam = exam_rows(c)
    out: list[tuple[float, dict]] = []   # (gap before, row)
    prev_t = 0.0
    placed_tests, placed_views, placed_exam, placed_topics = False, False, False, False
    for r in template:
        gap = max(0.0, r["t"] - prev_t) if out else 0.0
        prev_t = r["t"]
        verb, params = r["verb"], dict(r.get("params", {}))
        if verb == "ask" and "topic" in params:
            if not placed_topics:
                placed_topics = True
                out += [(gap if i == 0 else 4.0, {"verb": "ask", "params": {"topic": t}}) for i, t in enumerate(topics)]
            continue
        if verb == "time_skip" and not placed_imaging and imaging:
            placed_imaging = True
            g = gap
            for row in imaging:
                out.append((g, row))
                g = float(row["params"]["minutes"]) * 60 + 1 if row["verb"] == "time_skip" else 2.0
            gap = g
        if verb in CALL_VERBS:
            continue   # the template's own call is for its own patient; this case's calls follow its results
        if verb in TEST_VERBS:
            if verb == "view_result":
                if not placed_views:
                    placed_views = True
                    out += [(gap if i == 0 else 1.0, row) for i, row in enumerate(view)]
                    if calls and not placed_calls:
                        placed_calls = True
                        out += [(1.0, row) for row in calls]
            elif not placed_tests:
                placed_tests = True
                out += [(gap if i == 0 else 2.0, row) for i, row in enumerate(order)]
            continue
        if verb in EXAM_VERBS:
            if not placed_exam:
                placed_exam = True
                out += [(gap if i == 0 else 4.0, row) for i, row in enumerate(exam)]
            continue
        if verb == "assess_risk" and c.get("risk", {}).get("asa"):
            asa = c["risk"]["asa"]
            params = {"asa": str(asa["min"])}
            if asa.get("emergency"):
                params["emergency"] = "true"
        if verb == "checklist_item" and params.get("item") == "sign_in.05":
            params["response"] = "yes" if c.get("allergies") else "no"
        if answers.get("#no_treatment") and verb in ("check_treatment_timing", "request_medication", "document_treatment") and \
                (params.get("treatment") or params.get("class")) in answers["#no_treatment"]:
            continue   # a medicine the patient must not have (the nurse refuses it): the path goes on without it
        if verb == "checklist_item" and params.get("item") in answers:
            params["response"] = answers[params["item"]]   # the engine said the template's answer contradicts this patient
        if verb == "escalate" and drop_escalations and "consent" not in " ".join(params.values()).lower() and "capacity" not in " ".join(params.values()).lower():
            continue
        row = {"verb": verb}
        if params:
            row["params"] = params
        out.append((gap, row))
    t, rows = 0.0, []
    for gap, row in out:
        t += gap
        row = dict(row)
        row["t"] = round(t, 1)
        rows.append(row)
    return rows


def escalate_row(t: float, what: str) -> dict:
    return {"t": round(t, 1), "verb": "escalate", "params": {"role": "senior", "s": "the patient has " + what + " before the procedure", "b": what + " on the observations",
                                                             "a": "it may change the pathway", "r": "please review the patient"}}


def repair(rows: list[dict], extra_wait: int, escalations: list[tuple[float, str]]) -> list[dict]:
    """
    The engine's feedback put right: more time before the results are read (the patient back from the scan), and an escalation to the senior soon after each event the engine says
    was not escalated (at the event's own time: a long time skip is split there, since an event wants its answer within minutes).
    """
    out, t_shift = [], 0.0
    first_view = next((i for i, r in enumerate(rows) if r["verb"] == "view_result"), None)
    pending = sorted(escalations)
    for i, r in enumerate(rows):
        r = dict(r)
        if i == first_view and extra_wait:
            out.append({"t": round(r["t"] + t_shift, 1), "verb": "time_skip", "params": {"minutes": str(extra_wait)}})
            t_shift += extra_wait * 60 + 1
        start = r["t"] + t_shift
        # an escalation due before this row: after the previous row
        while pending and pending[0][0] <= start:
            at, what = pending.pop(0)
            out.append(escalate_row(max(at, (out[-1]["t"] + 1) if out else 0), what))
        if r["verb"] == "time_skip":
            minutes = float(r["params"]["minutes"])
            end = start + minutes * 60
            split = False
            while pending and pending[0][0] < end:   # split the skip at the event, escalate, skip the rest
                at, what = pending.pop(0)
                first = max(1.0, round((at - start) / 60.0, 1))
                out.append({"t": round(start, 1), "verb": "time_skip", "params": {"minutes": f"{first:g}"}})
                start += first * 60 + 1
                out.append(escalate_row(start, what))
                start += 2
                minutes = max(0.0, (end - start) / 60.0)
                split = True
            if minutes >= 0.1:
                out.append({"t": round(start, 1), "verb": "time_skip", "params": {"minutes": f"{round(minutes, 1):g}"}})
            if split:
                t_shift += 4.0   # the extra skip and the escalation take a few seconds: later rows move on by as much
            continue
        r["t"] = round(start, 1)
        out.append(r)
    return out


def clock_seconds(text: str) -> float:
    h, m, s = text.split(":")
    return (int(h) - 8) * 3600 + int(m) * 60 + float(s)


ESCALATION_WORDS = {"hr": "a fast heart rate", "bp": "a low blood pressure", "temp": "an abnormal temperature", "rr": "a fast breathing rate", "spo2": "low oxygen saturation",
                    "news": "a high early warning score", "k": "a high potassium", "potassium": "a high potassium", "glucose": "a low blood sugar", "lactate": "a high lactate"}


def solve_full(cid: str) -> tuple[list[dict] | None, str]:
    c = case(cid)
    best = None
    for name, template in full_templates():
        for drop in (False, True):
            extra_wait, escalations, answers = 0, [], {}
            for _ in range(6):
                rows = repair(substitute(c, template, drop, answers), extra_wait, escalations)
                verdict, log = play(cid, rows)
                bad = bad_items(verdict)
                refused = [f"{e['verb']}:{e.get('reject')}" for e in log if e.get("accepted") is False]
                result = verdict.get("result")
                if result == "SUCCESS" and not bad and not refused:
                    return rows, f"SUCCESS {verdict.get('end_state')} from {name}" + (f" +{extra_wait} min" if extra_wait else "") + (f" +escalate {escalations}" if escalations else "")
                score = -1000 if result in (None, "ERROR") else (result == "SUCCESS") * 100 - len(bad) * 10 - len(refused)
                if best is None or score > best[0]:
                    best = (score, f"{result} {verdict.get('end_state')} from {name} bad={bad} refused={refused[:6]}")
                changed = False
                if any(r.endswith("NOT_READY") for r in refused) and extra_wait < 240:
                    extra_wait += 60; changed = True
                for e in log:
                    if e.get("verb") == "document_treatment" and e.get("accepted") is False and e.get("reject") == "NOT_GIVEN":
                        t_id = e.get("params", {}).get("treatment", "")
                        if t_id and t_id not in answers.get("#no_treatment", []):
                            answers.setdefault("#no_treatment", []).append(t_id); changed = True
                    for eff in e.get("effects", []):
                        if eff.startswith("contradiction:"):
                            item = eff.split(":", 1)[1]
                            given = e.get("params", {}).get("response", "")
                            options = [x for x in ("yes", "no", "na") if x != given and x != answers.get(item + "#tried", "")]
                            if options:
                                answers[item + "#tried"] = given
                                answers[item] = options[0]; changed = True
                timeline = verdict.get("facts", {}).get("timeline", [])
                for b in bad:
                    if b.endswith("_not_escalated"):
                        key = b.split(".", 1)[1].replace("e_", "", 1).replace("_not_escalated", "")
                        words = next((w for k, w in ESCALATION_WORDS.items() if k in key.split("_")), key.replace("_", " "))
                        missed_at = next((clock_seconds(x["time"]) for x in timeline if x.get("text") == b), None)
                        if missed_at is not None:
                            due = missed_at - 300 + 30      # the event fired 5 minutes before it was counted missed; answer 30 s after it fired
                            if all(abs(due - at) > 1 for at, _ in escalations):
                                escalations.append((due, words)); changed = True
                if not changed:
                    break
    return None, best[1] if best else "no template"


def main(argv: list[str]) -> int:
    dry = "--dry" in argv
    todo = [f"SC-{n}" for n in range(1, 33) if not (GOLDEN / f"SC-{n}_correct_p1.actions.json").exists()]
    written = 0
    for cid in todo:
        c = case(cid)
        if c.get("status", "").startswith("DRAFT"):
            print(f"{cid}: skipped (draft)")
            continue
        only = [a for a in argv if a.startswith("SC-")]
        if only and cid not in only:
            continue
        rows, note = solve_full(cid) if c["expected_end_state"] == "ready" else solve_short(cid)
        print(f"{cid}: {'OK ' if rows else 'NO '}{note}")
        if rows and not dry:
            (GOLDEN / f"{cid}_correct_p1.actions.json").write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8", newline="\n")
            written += 1
    print(f"written {written}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
