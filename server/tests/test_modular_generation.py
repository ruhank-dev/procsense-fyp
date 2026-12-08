"""The modular generator (ADR-0033): many genuinely different cases, every one valid, engine-proved, personalised, and no answers handed to the quiz.

The engine tests need procsense-sim (`dotnet build src/ProcSense.Cli -c Release`, or ENGINE_CLI); without it they are skipped with that reason.
"""
from __future__ import annotations

import pytest

from server.config import Settings
from server.generation import contracts, history as H, live, modular, package as package_module

ENGINE = Settings(_env_file=None, database_url="postgresql+psycopg://x:x@localhost:5432/x", supabase_url="https://example.supabase.co", supabase_publishable_key="x").generator_engine()
needs_engine = pytest.mark.skipif(not ENGINE, reason="build the engine: dotnet build src/ProcSense.Cli -c Release")


def _all() -> list[list[str]]:
    return [list(ids) for scenario in ("S1", "S2") for size in (1, 2, 3) for ids in modular.combinations(scenario, size)]


def _entry(n: int, behaviours: dict, modules: list[str], scenario: str = "S2") -> H.HistoryEntry:
    return H.HistoryEntry("T-ABCD2345", f"6f1c1c1e-0000-4000-8000-{n:012d}", "GEN", "VAR-S2-PC", "P1", behaviours, "2026-12-01T08:00:00Z",
                          fingerprint=modular.fingerprint(scenario, modules), levels={"clinical": modules})


def test_there_are_many_different_combinations_and_each_passes_the_projects_validators():
    combos = _all()
    assert len(combos) >= 200
    assert len({modular.fingerprint(c[0].split(".")[0].upper(), c) for c in combos}) == len(combos)
    for ids in combos:
        case = modular.compose(ids, seed=7)
        report = package_module.validate(live.assemble(case, ids, 7, "0" * 16), live._library())
        assert report["passed"], (ids, report["defects"][:3])


def test_ranking_practises_weak_areas_and_leaves_played_cases_to_the_end():
    weak_consent = [_entry(1, {"b05": [0, 3], "b07": [0, 3]}, ["s2.urine_mimic"])]
    first = [live.rank("S2", "beginner", weak_consent, set(), seed)[0][0] for seed in range(12)]
    modules = modular.by_id()
    assert sum(modules[i]["focus"] == "consent" for i in first) >= 10
    order = live.rank("S2", "beginner", weak_consent, set(), 1)
    assert order[-1] == ["s2.urine_mimic"]
    assert live.rank("S2", "beginner", [], {modular.fingerprint("S2", ["s2.ectopic"])}, 3)[-1] == ["s2.ectopic"]


@needs_engine
@pytest.mark.parametrize("scenario,level", [("S1", "beginner"), ("S1", "advanced"), ("S2", "advanced")])
def test_a_delivered_case_is_proved_sealed_and_guided_only_in_practice(scenario, level):
    practice = live.build(scenario, level, [], ENGINE, mode="practice", seed=5)
    quiz = live.build(scenario, level, [], ENGINE, mode="assessment", seed=5)
    assert practice.package and quiz.package, (practice.rejected, quiz.rejected)
    assert practice.package["training_path"] and "training_path" not in quiz.package
    for pkg in (practice.package, quiz.package):
        assert package_module.verify_seal(pkg)
        assert pkg["quality"]["proof"]["credits"] > 0 and pkg["quality"]["proof"]["assessment_credits"] > 0   # the baseline of the 100-point score
        assert not contracts.errors("scenario_package", pkg)


@needs_engine
@pytest.mark.parametrize("ids", [[m["id"]] for m in modular.spec()["modules"]], ids=lambda ids: ids[0])
def test_every_problem_module_can_be_completed_correctly_and_an_unsafe_run_is_failed(ids):
    case = modular.compose(ids, seed=11)
    proof, why = live.check(case, live.assemble(case, ids, 11, "0" * 16), ENGINE)
    assert proof, why
