"""Modular scenario composition: a routine base patient plus 1 to 3 problem modules (modules.json), each copied from an approved case.

    from server.generation import modular
    combos = modular.combinations("S1")                       # every compatible set of modules
    case = modular.compose(combos[0], seed=7, serial=1)       # a case file, deterministic for the same arguments

Nothing clinical is written here: history answers, findings, results, observations, problems and decisions are copied from the source cases; names and pronouns are replaced by tokens so a sentence fits the new
patient. Whether a combination is actually playable is decided by the engine, not here (pathfinder.py): a case that cannot be completed correctly is never delivered.
"""
from __future__ import annotations

import copy
import datetime as dt
import hashlib
import itertools
import json
import random
import sys
from functools import lru_cache
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SPEC = Path(__file__).resolve().parent / "modules.json"
CASES = ROOT / "content" / "case_files"
BLOCKS = ROOT / "content" / "blocks"
MAX_MODULES = 3
END_ORDER = ["ready", "delayed", "postponed", "redirected"]
TYPE_ORDER = ["life_threat", "safety_blocker", "time_critical", "pathway_changing", "optimisable", "information_only"]
NO_ANSWER = ("None.", "Never.", "No illnesses.", "None except paracetamol sometimes.", "No previous operations.")
PREGNANCY_TESTS = ("Urine pregnancy test", "Pregnancy test")
INFLAMMATION = ("WBC", "CRP")   # raised in most of these patients: two modules may both report one, and the higher value is the one shown
DAYS = ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth", "thirteenth", "fourteenth", "fifteenth", "sixteenth", "seventeenth", "eighteenth",
        "nineteenth", "twentieth", "twenty-first", "twenty-second", "twenty-third", "twenty-fourth", "twenty-fifth", "twenty-sixth", "twenty-seventh", "twenty-eighth"]
MONTHS = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"]
# the observation fields a module may change, and which direction is the more abnormal one (the worst value of the chosen modules wins)
WORSE = {"heart_rate": max, "respiratory_rate": max, "temperature_c": max, "pain_score": max, "systolic_bp": min, "diastolic_bp": min, "spo2": min}


@lru_cache
def spec() -> dict:
    return json.loads(SPEC.read_text(encoding="utf-8"))


@lru_cache
def _case_text(case_id: str) -> str:
    return (CASES / f"{case_id}.json").read_text(encoding="utf-8")


def source_case(case_id: str) -> dict:
    return json.loads(_case_text(case_id))


def by_id() -> dict[str, dict]:
    return {m["id"]: m for m in spec()["modules"]}


def _tests(module: dict) -> set[str]:
    ids = set(module.get("results", []))
    return {r["test"] for r in source_case(module["source"])["results"] if r["id"] in ids}


def age_range(modules: list[dict]) -> tuple[int, int]:
    base = spec()["bases"][modules[0]["scenario"]]["age"]
    low, high = max(m.get("age", base)[0] for m in modules), min(m.get("age", base)[1] for m in modules)
    return low, high


def why_not(modules: list[dict]) -> list[str]:
    """Why these modules cannot be one patient (empty list: they can)."""
    why = []
    if len({m["scenario"] for m in modules}) > 1:
        return ["different operations"]
    if len({m["sex"] for m in modules if m.get("sex")}) > 1:
        why.append("different sexes required")
    low, high = age_range(modules)
    if low > high:
        why.append("no age fits all")
    for a, b in itertools.combinations(modules, 2):
        pair = f"{a['id']} + {b['id']}"
        if a["id"] == b["id"] or b["id"] in a.get("conflicts", []) or a["id"] in b.get("conflicts", []):
            why.append(f"{pair}: excluded")
        for key in ("topics", "exam", "imaging", "slots"):
            if set(a.get(key, [])) & set(b.get(key, [])):
                why.append(f"{pair}: both set {key}")
        if (_tests(a) & _tests(b)) - set(INFLAMMATION):
            why.append(f"{pair}: both report the same test")
    # a module that replaces the diagnosis (not appendicitis) cannot sit with one that assumes appendicitis surgery
    if any(m.get("replaces_diagnosis") for m in modules) and any(m["id"] in ("s2.dehydration_aki", "s2.declines_surgery") for m in modules):
        why.append("a different diagnosis against a module that assumes appendicitis")
    if any(m["id"] == "s2.declines_surgery" for m in modules) and any(m["id"] in ("s2.urine_mimic", "s2.pregnancy_appendicitis") for m in modules):
        why.append("antibiotics-only choice is described for simple appendicitis only")
    return why


def combinations(scenario: str, size: int | None = None) -> list[tuple[str, ...]]:
    """Every compatible set of 1 to 3 modules of a scenario, as sorted module ids."""
    modules = [m for m in spec()["modules"] if m["scenario"] == scenario]
    out = []
    for n in ([size] if size else range(1, MAX_MODULES + 1)):
        for combo in itertools.combinations(modules, n):
            if not why_not(list(combo)):
                out.append(tuple(sorted(m["id"] for m in combo)))
    return out


def fingerprint(scenario: str, module_ids) -> str:
    """What makes two generated cases the same clinical problem: the operation and the set of modules (never the name or the age)."""
    return hashlib.sha256(f"{scenario}|{'|'.join(sorted(module_ids))}".encode()).hexdigest()[:16]


def _names() -> tuple[dict[str, list[str]], list[str]]:
    first, last = {"F": [], "M": []}, []
    for path in sorted((BLOCKS / "NAME").glob("*.json")):
        b = json.loads(path.read_text(encoding="utf-8"))
        if b["attributes"]["part"] == "last":
            last.append(b["attributes"]["text"])
        else:
            for sex in ("F", "M"):
                if f"sex:{sex}" in b.get("requires", []) + b.get("tags", []):
                    first[sex].append(b["attributes"]["text"])
    return first, last


def _occupation(rng: random.Random, sex: str, age: int) -> str:
    if age < 18:
        return "student"
    jobs = []
    for path in sorted((BLOCKS / "DEM").glob("*.json")):
        a = json.loads(path.read_text(encoding="utf-8"))["attributes"]
        if a["sex"] == sex and abs(a["age"] - age) <= 15 and "student" not in a["occupation"] and "retired" not in a["occupation"]:
            jobs.append(a["occupation"])
    return rng.choice(jobs) if jobs else ("retired" if age >= 65 else "office worker")


def _identity(rng: random.Random, modules: list[dict], reference: str) -> dict:
    required = {m["sex"] for m in modules if m.get("sex")}
    sex = required.pop() if required else rng.choice("FM")
    low, high = age_range(modules)
    if not any(m.get("age", [0])[0] == m.get("age", [0, 1])[-1] for m in modules):          # no module fixes the age: stay near the base patient's adult range
        low = max(low, 18)
    age = rng.randint(low, high)
    first, last = _names()
    taken = {source_case(p.stem)["identity"]["full_name"] for p in CASES.glob("*.json")}
    name = next(n for n in (f"{rng.choice(first[sex])} {rng.choice(last)}" for _ in range(200)) if n not in taken)
    ref = dt.date.fromisoformat(reference)
    month, day = rng.randint(1, 12), rng.randint(1, 28)
    born = dt.date(ref.year - age - (1 if (month, day) > (ref.month, ref.day) else 0), month, day)
    title = "Mr" if sex == "M" else rng.choice(["Mrs", "Ms"]) if age >= 25 else "Ms"
    return {"title": title, "full_name": name, "sex": sex, "age": age, "occupation": _occupation(rng, sex, age), "dob": born.isoformat(), "mrn": f"{rng.randint(100000, 999999)}"}


def _plain(item: dict) -> dict:
    item = copy.deepcopy(item)
    item.pop("variant", None)
    return item


def _base_items(items: list[dict]) -> list[dict]:
    return [_plain(i) for i in items if i.get("variant") in (None, "base")]


def _source_items(module: dict, key: str, ids) -> list[dict]:
    wanted = set(ids)
    return [_plain(i) for i in source_case(module["source"])[key] if i["id"] in wanted and i.get("variant") in (None, "base", module.get("variant"))]


def _join(old: str, new: str) -> str:
    if old in NO_ANSWER:
        return new
    return old if new in old else f"{old} {new}"


def _history(case: dict, modules: list[dict], sex: str, age: int, replaced: bool) -> list[dict]:
    history = _base_items(case["history"])

    def entry(topic):
        return next((h for h in history if h["topic"] == topic), None)

    owned = set()
    for m in modules:
        for topic in m.get("topics", []):
            theirs = [_plain(h) for h in source_case(m["source"])["history"] if h["topic"] == topic and h.get("variant") in (None, "base")]
            history = [h for h in history if h["topic"] != topic] + theirs
            owned.add(topic)
    for m in modules:
        for topic, sentence in m.get("add", {}).items():
            mine = entry(topic)
            if mine is None:
                theirs = next(_plain(h) for h in source_case(m["source"])["history"] if h["topic"] == topic)
                history.append({**theirs, "answer": sentence})
            else:
                mine["answer"] = _join(mine["answer"], sentence)
        history += _source_items(m, "history", m.get("extra_history", []))
    if "pregnancy" not in owned and (h := entry("pregnancy")):
        h["answer"] = "Not applicable." if sex == "M" else "Past the menopause." if age >= 52 else "Last period 2 weeks ago; she agrees to a test."
    if sex == "M" and (h := entry("previous_anaesthetic")) and "Caesarean" in h["answer"]:
        h["answer"] = "No previous anaesthetics."
    if sex == "F" and "red_flags" not in owned and (h := entry("red_flags")):
        h["answer"] = h["answer"].replace(", no testicle pain", "")
    return history


def _results(case: dict, modules: list[dict], sex: str, age: int, replaced: bool) -> list[dict]:
    results = [] if replaced else _base_items(case["results"])
    added = []
    for m in modules:
        added += _source_items(m, "results", m.get("results", []))
    for test in INFLAMMATION:
        same = [r for r in added if r["test"] == test]
        if len(same) > 1:
            worst = max(same, key=lambda r: float(r["value"]))
            added = [r for r in added if r["test"] != test or r is worst]
    tests, ids = {r["test"] for r in added}, {r["id"] for r in added}
    results = [r for r in results if r["test"] not in tests and r["id"] not in ids]
    expects_test = sex == "F" and age < 52
    if not expects_test:
        results = [r for r in results if r["test"] not in PREGNANCY_TESTS]
    results += added
    if expects_test and not any(r["test"] in PREGNANCY_TESTS for r in results):
        negative = next(_plain(r) for r in source_case("VAR-S1-A")["results"] if r["id"] == "lab.upt")
        negative.pop("source_row", None)   # the row belongs to a case this one is not made from
        negative["origin"] = "authored"
        results.append(negative)
    return results


def _examination(case: dict, modules: list[dict], sex: str, replaced: bool) -> list[dict]:
    exam = _base_items(case["examination"])
    added = []
    for m in modules:
        added += _source_items(m, "examination", m.get("exam", []))
    systems, ids = {e["system"] for e in added}, {e["id"] for e in added}
    exam = [e for e in exam if e["id"] not in ids and e["system"] not in systems and not (replaced and e["abnormal"]) and not (sex == "F" and e["system"] == "testicles")]
    return exam + added


def _observations(case: dict, modules: list[dict], replaced: bool) -> list[dict]:
    first = _plain(case["observations"][0])
    changed: dict[str, list] = {}
    for m in modules:
        theirs = source_case(m["source"])["observations"][0]
        for field in m.get("observations", []):
            changed.setdefault(field, []).append(theirs[field])
    if not changed:
        return _base_items(case["observations"])
    for field, values in changed.items():
        if field not in WORSE:
            first[field] = values[0]
        elif replaced:
            first[field] = WORSE[field](values)
        else:
            first[field] = WORSE[field](values + [first[field]])
    first["note"] = "Observations of the generated patient."
    sys.path.insert(0, str(ROOT / "tools" / "content"))
    import news2  # type: ignore
    first["news2"] = news2.score(first["heart_rate"], first["systolic_bp"], first["respiratory_rate"], first["spo2"], first["temperature_c"], first["acvpu"], first["oxygen"])
    return [first]


def _tokens(identity: dict) -> dict[str, str]:
    female = identity["sex"] == "F"
    return {"[He]": "She" if female else "He", "[he]": "she" if female else "he", "[him]": "her" if female else "him", "[his]": "her" if female else "his", "[his_own]": "hers" if female else "his",
            "[name]": f"{identity['title']} {identity['full_name'].split()[-1]}", "[first]": identity["full_name"].split()[0]}


def _rewrite(node, replacements, tokens):
    if isinstance(node, dict):
        return {k: _rewrite(v, replacements, tokens) for k, v in node.items()}
    if isinstance(node, list):
        return [_rewrite(v, replacements, tokens) for v in node]
    if not isinstance(node, str):
        return node
    for old, new in replacements:
        node = node.replace(old, new)
    for token, value in tokens.items():
        node = node.replace(token, value)
    return node


def _unique(values) -> list:
    return list(dict.fromkeys(v for v in values if v))


def compose(module_ids, seed: int, serial: int = 1) -> dict:
    """A composed case file for these modules. The same ids, seed and serial give the same case."""
    table = by_id()
    modules = [table[i] for i in sorted(module_ids)]
    if bad := why_not(modules):
        raise ValueError("; ".join(bad))
    scenario = modules[0]["scenario"]
    base_spec = spec()["bases"][scenario]
    base = source_case(base_spec["case"])
    rng = random.Random(f"{seed}|{serial}|{'|'.join(m['id'] for m in modules)}")
    identity = _identity(rng, modules, base["reference_date"])
    sex, age, name = identity["sex"], identity["age"], identity["full_name"]
    replaced = any(m.get("replaces_diagnosis") for m in modules)
    sources = [source_case(m["source"]) for m in modules]

    dropped_decisions = set(base_spec["drop_decisions"]) | {d for m in modules for d in m.get("drop_base_decisions", [])}
    if any("ultrasound_appendix" in m.get("imaging", []) for m in modules):
        dropped_decisions |= {"pc.d2", "pc.d3"}
    problems = [] if replaced else [p for p in _base_items(base["problems"]) if p["id"] not in base_spec["drop_problems"]]
    decisions = [] if replaced else [d for d in _base_items(base["decisions"]) if d["id"] not in dropped_decisions]
    for m in modules:
        problems += _source_items(m, "problems", m["problems"])
        decisions += _source_items(m, "decisions", m["decisions"])
    problems.sort(key=lambda p: (TYPE_ORDER.index(p["type"]), p["rank"], p["id"]))
    for rank, p in enumerate(problems, 1):
        p["rank"] = rank

    born = dt.date.fromisoformat(identity["dob"])
    allergic = next((source_case(m["source"]) for m in modules if m.get("allergies")), base)
    asa_low = max([base["risk"]["asa"]["min"]] + [s["risk"]["asa"]["min"] for s in sources])
    asa_high = max([base["risk"]["asa"]["max"]] + [s["risk"]["asa"]["max"] for s in sources])
    observations = _observations(base, modules, replaced)
    top = problems[0]
    case = copy.deepcopy(base)
    for gone in ("approval", "variant_end_states", "responsible_adult", "pregnant", "facts"):
        case.pop(gone, None)
    case.update({
        "id": f"GEN-{scenario}-{seed % 10000:04d}-{serial % 1000:03d}", "walkthrough_label": "Generated practice case", "tier": "P2", "synthetic": True, "created_by": "composer",
        "status": "GENERATED_PRACTICE_ONLY", "base_card": None, "identity": identity,
        "spoken_identity_answer": f"{name}, {DAYS[born.day - 1]} of {MONTHS[born.month - 1]} {born.year}.",
        "wristband": {"name_text": name.upper(), "dob_text": born.strftime("%d/%m/%Y"), "mrn_text": "MR " + identity["mrn"]},
        "allergies": allergic["allergies"], "allergy_answer": allergic["allergy_answer"],
        "reason_answer": next((s["reason_answer"] for m, s in zip(modules, sources) if "complaint" in m.get("topics", [])), base["reason_answer"]),
        "history": _history(base, modules, sex, age, replaced), "observations": observations, "examination": _examination(base, modules, sex, replaced),
        "results": _results(base, modules, sex, age, replaced), "problems": problems, "decisions": decisions,
        "expected_end_state": max([m["end"] for m in modules], key=END_ORDER.index),
        "scores": [{"name": "NEWS2", "value": str(observations[0]["news2"]), "note": "Computed from the starting observations", "origin": "authored"}],
        "verification": _unique(v for s in [base] + sources for v in s["verification"]),
        "risk": {"asa": {**base["risk"]["asa"], "min": asa_low, "max": asa_high, "why": "The highest ASA grade among the patient's conditions, as graded in the approved cases they come from.", "origin": "authored"},
                 "plan": base["risk"]["plan"]},
    })
    case["presentation"] = {**base["presentation"], "summary": f"{identity['title']} {name}, {age}, {identity['occupation']}, is here for {base_spec['operation']}."}
    case["paths"] = {"correct": _unique(x for s in sources for x in s["paths"]["correct"]), "incorrect": [x for s in sources for x in s["paths"]["incorrect"]],
                     "missed": _unique(x for s in sources for x in s["paths"]["missed"]), "recovery": _unique(x for s in sources for x in s["paths"]["recovery"])}
    lead = next(s for m, s in zip(modules, sources) if top["id"] in m["problems"]) if any(top["id"] in m["problems"] for m in modules) else sources[0]
    case["debrief"] = {**lead["debrief"], "recognised": [p["label"] for p in problems], "missed": _unique(x for s in sources for x in s["debrief"]["missed"]),
                       "priority": top["label"], "why_priority": top["why"]}
    if any(m.get("pregnant") for m in modules):
        case["pregnant"] = True
    if adult := base.get("responsible_adult"):
        if scenario == "S2" and sex == "M" and age < 30:
            case["responsible_adult"] = adult
    if facts := _unique(f for m, s in zip(modules, sources) for f in s.get("facts", [])):
        case["facts"] = facts
    # the engine finds each module's problem by its source case's rules, and shows the scan report of the case the module says
    case["composition"] = {"template": scenario, "seed": seed, "spine": base["id"], "blocks": [], "modules": [m["id"] for m in modules], "sources": sorted({m["source"] for m in modules}),
                           "imaging": {study: m["source"] for m in modules for study in m.get("imaging", [])}}
    replacements = sorted(spec()["text"].items(), key=lambda kv: -len(kv[0]))
    tokens = _tokens(identity)
    for key in ("history", "examination", "results", "problems", "decisions", "paths", "debrief", "risk"):
        case[key] = _rewrite(case[key], replacements, tokens)
    return case
