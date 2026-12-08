"""A personalised case on request: pick problem modules from the person's history, compose, check, prove with the engine, seal (ADR-0033).

    result = live.build("S1", "advanced", entries, engine, mode="assessment")
    result.package     # a sealed ScenarioPackage, or None
    result.rejected    # [{"modules", "reason"}] the combinations that failed a check (logged by the caller)

Nothing is delivered unless it passes the case schema and the project's validators, the engine can complete it correctly and, for a patient who must not be operated on, the engine fails a run that goes ahead anyway.
Practice mode gets the engine's accepted run as `training_path`; assessment mode never does. No language model is involved.
"""
from __future__ import annotations

import hashlib
import json
import random
import secrets
from collections import Counter
from dataclasses import dataclass, field
from functools import lru_cache

from . import history as H
from . import modular, package as package_module, pathfinder

GENERATOR = "modular-1"
SIZES = {"beginner": (1,), "advanced": (2, 3)}
MAX_ATTEMPTS = 4
RECENT = 10
# which assessed behaviours (content/assessment/mapping.json) a module's focus gives practice in: a teaching heuristic for choosing cases, never used for scoring
FOCUS_BEHAVIOURS = {
    "history": ("b01", "b02", "b03", "b09"), "allergy": ("b02", "b13"), "medicines": ("b02", "b14", "b16"), "fasting": ("b13", "b19", "b21"), "bloods": ("b14", "b16", "b22"),
    "examination": ("b09", "b14"), "ecg": ("b14", "b16"), "pregnancy": ("b13", "b21"), "consent": ("b04", "b05", "b07"), "imaging": ("b14", "b16"),
}


@dataclass
class Result:
    package: dict | None
    rejected: list[dict] = field(default_factory=list)
    focus: list[str] = field(default_factory=list)   # the weak areas this case was chosen for
    modules: list[str] = field(default_factory=list)  # the problem modules the case combines


def weaknesses(entries: list[H.HistoryEntry]) -> dict[str, int]:
    """behaviour -> how many more penalties than credits it had in the recent sessions (only the weak ones)."""
    balance: Counter = Counter()
    for e in entries[-RECENT:]:
        for behaviour, (credits, penalties) in e.behaviours.items():
            balance[behaviour] += penalties - credits
    return {b: n for b, n in balance.items() if n > 0}


def rank(scenario: str, level: str, entries: list[H.HistoryEntry], exclude: set[str], seed: int, recent_modules: list[str] | None = None) -> list[list[str]]:
    """Module combinations, best first: ones that practise weak behaviours and use problems not met lately; a combination already played comes only after every unplayed one.
    `recent_modules` are the problems of cases handed over or prepared but not yet played (DT-327): they count as met, so a case prepared ahead is not the same problems under a new name."""
    modules = modular.by_id()
    weak = weaknesses(entries)
    met = Counter(m for e in entries[-RECENT:] for m in e.levels.get("clinical", []))
    met.update(recent_modules or [])
    played = {e.fingerprint for e in entries} | exclude
    dice = random.Random(seed)
    scored = []
    for size in SIZES[level]:
        for ids in modular.combinations(scenario, size):
            wanted = sum(min(3, sum(weak.get(b, 0) for b in FOCUS_BEHAVIOURS.get(modules[i]["focus"], ()))) for i in ids) / size
            score = wanted - sum(met[i] for i in ids) + dice.random() * 2
            scored.append((modular.fingerprint(scenario, ids) in played, -score, ids))
    scored.sort(key=lambda x: (x[0], x[1]))
    return [list(ids) for _, _, ids in scored]


@lru_cache
def _library() -> list[dict]:
    package_module._stage_b()
    from composer import blocks  # type: ignore
    return blocks.load_cases()


def _content_hash() -> str:
    return json.loads((pathfinder.ROOT / "content" / "manifest.json").read_text(encoding="utf-8"))["content_hash"]


def assemble(case: dict, ids: list[str], seed: int, request_id: str) -> dict:
    scenario = case["scenario"]
    return {"version": 1, "id": case["id"], "status": "GENERATED_PRACTICE_ONLY", "request_id": request_id, "case": case,
            "provenance": {"generator": GENERATOR, "seed": seed, "spine": case["composition"]["spine"], "blocks": ids, "content_hash": _content_hash(), "packs": {}, "stages": ["compose", "validate", "engine-proof"]},
            "fingerprint": modular.fingerprint(scenario, ids),
            "fingerprint_levels": {"structural": [case["expected_end_state"]], "clinical": sorted(ids), "surface": [case["identity"]["full_name"]]}}


def check(case: dict, pkg: dict, engine: list[str]) -> tuple[pathfinder.Result | None, str]:
    """(the engine's accepted run, "") when the package may be delivered, else (None, why not)."""
    report = package_module.validate(pkg, _library())
    if not report["passed"]:
        return None, "; ".join(f"{d['code']}: {d['detail']}" for d in report["defects"][:3])
    proof = pathfinder.solve(case, engine)
    if proof.rows is None:
        return None, "engine: " + proof.note
    if case["expected_end_state"] in ("postponed", "redirected") and pathfinder.unsafe_run_passes(case, engine):
        return None, "engine: going ahead to theatre was not failed"
    return proof, ""


def build(scenario: str, level: str, entries: list[H.HistoryEntry], engine: list[str], mode: str = "practice", exclude: set[str] | None = None, seed: int | None = None, trainee: str = "",
          recent_modules: list[str] | None = None) -> Result:
    seed = secrets.randbelow(1_000_000) if seed is None else seed
    request_id = hashlib.sha256(f"{trainee}|{scenario}|{level}|{mode}|{seed}".encode()).hexdigest()[:16]
    weak = weaknesses(entries)
    result = Result(None)
    for attempt, ids in enumerate(rank(scenario, level, entries, exclude or set(), seed, recent_modules)[:MAX_ATTEMPTS]):
        case = modular.compose(ids, seed=seed, serial=attempt + 1)
        pkg = assemble(case, ids, seed, request_id)
        proof, why = check(case, pkg, engine)
        if proof is None:
            result.rejected.append({"modules": ids, "reason": why})
            continue
        if mode == "practice":
            pkg["training_path"] = [{"verb": r["verb"], **({"params": {k: str(v) for k, v in r["params"].items()}} if r.get("params") else {})} for r in proof.guide]
        pkg["quality"] = {"proof": {"steps": len(proof.guide), "end_state": pathfinder.END_STATES[case["expected_end_state"]], **pathfinder.credit_totals(case, proof.rows, engine)}}
        result.modules = list(ids)
        result.package = package_module.seal(pkg, {"scenario": scenario, "level": level, "seed": seed, "exclusions": {}})
        result.focus = sorted({modular.by_id()[i]["focus"] for i in ids if any(b in weak for b in FOCUS_BEHAVIOURS.get(modular.by_id()[i]["focus"], ()))})
        break
    return result
