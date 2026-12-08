"""Cases prepared ahead (DT-327): two requests never get the same case, a failed background build is logged and blocks nothing, no more than `ahead` wait,
old handed-over rows are trimmed, and the person's export and deletion cover the table."""
from __future__ import annotations

import logging
import uuid

import pytest
from sqlalchemy import func, select
from sqlalchemy.orm import Session as DbSession

from server.generation import prefetch
from server.models.prepared_case import PreparedCase
from server.repositories import prepared_cases as table
from server.repositories import privacy as privacy_repository
from server.repositories import sessions as package_repository
from server.tests.test_verification import world  # noqa: F401  (an organisation, a trainee and the stand-in engine)

pytestmark = pytest.mark.db
KEY = ("S1", "beginner", "practice")


def package(s: DbSession, n: int) -> str:
    digest = f"{n:064x}"
    package_repository.store_package(s, digest, b"{}")
    return digest


def add(s: DbSession, user: uuid.UUID, n: int, served: bool = False) -> PreparedCase:
    return table.add(s, user, *KEY, package(s, n), f"GEN-{n}", "SC-1", f"fp-{n}", ["m1"], ["f1"], served=served)


def count(engine, **where) -> int:
    with DbSession(engine) as s:
        q = select(func.count()).select_from(PreparedCase)
        for k, v in where.items():
            q = q.where(getattr(PreparedCase, k) == v)
        return s.scalar(q)


def test_two_requests_at_once_never_take_the_same_case(world):
    with DbSession(world.api.engine) as s:
        add(s, world.trainee, 1)
        add(s, world.trainee, 2)
        s.commit()
    first, second = DbSession(world.api.engine), DbSession(world.api.engine)
    try:
        a = table.take(first, world.trainee, *KEY)            # first transaction holds its row lock
        b = table.take(second, world.trainee, *KEY)           # the second skips the locked row instead of waiting or taking it too
        assert a is not None and b is not None and a.id != b.id
        with DbSession(world.api.engine) as third:
            assert table.take(third, world.trainee, *KEY) is None              # both rows are locked: nothing left for a third
        first.commit()
        second.commit()
    finally:
        first.close()
        second.close()
    with DbSession(world.api.engine) as s:
        assert table.take(s, world.trainee, *KEY) is None                       # both were handed over
    assert count(world.api.engine) == 2


def test_a_failed_background_build_is_logged_and_does_not_block_the_next(world, monkeypatch, caplog):
    monkeypatch.setattr(prefetch, "session_factory", lambda: DbSession(world.api.engine))
    queued = []
    monkeypatch.setattr(prefetch, "spawn", queued.append)

    def broken(*a, **k):
        raise RuntimeError("model unavailable")
    monkeypatch.setattr(prefetch, "build_and_keep", broken)
    assert prefetch.schedule(world.trainee, "T-X", *KEY, ["engine"], 1)
    assert not prefetch.schedule(world.trainee, "T-X", *KEY, ["engine"], 1)        # one build per key at a time
    with caplog.at_level(logging.ERROR, logger="procsense.generation"):
        queued.pop()()
    assert "preparing the next case failed" in caplog.text
    assert prefetch.schedule(world.trainee, "T-X", *KEY, ["engine"], 1)            # the failure freed the key
    queued.clear()
    prefetch._running.clear()


def test_no_more_than_ahead_cases_wait(world, monkeypatch):
    monkeypatch.setattr(prefetch, "session_factory", lambda: DbSession(world.api.engine))
    built = []

    def fake_build(db, user_id, pseudonym, scenario, level, mode, engine, **k):
        built.append(1)
        row = add(db, user_id, 100 + len(built))
        db.commit()
        return row, None
    monkeypatch.setattr(prefetch, "build_and_keep", fake_build)
    prefetch.prepare(world.trainee, "T-X", *KEY, ["engine"], 2)
    prefetch.prepare(world.trainee, "T-X", *KEY, ["engine"], 2)          # already topped up: builds nothing more
    assert len(built) == 2 and count(world.api.engine, user_id=world.trainee) == 2


def test_old_handed_over_rows_are_trimmed_and_waiting_ones_kept(world):
    with DbSession(world.api.engine) as s:
        for n in range(table.KEEP + 5):
            add(s, world.trainee, n, served=True)
        add(s, world.trainee, 999)                                        # one waiting
        assert table.prune(s, world.trainee) == 5
        s.commit()
    assert count(world.api.engine, user_id=world.trainee) == table.KEEP + 1
    with DbSession(world.api.engine) as s:
        assert table.waiting(s, world.trainee, *KEY) == 1


def test_the_export_lists_prepared_cases_and_deleting_the_person_removes_them(world):
    from server.models.accounts import Profile
    with DbSession(world.api.engine) as s:
        add(s, world.trainee, 7, served=True)
        add(s, world.trainee, 8)
        s.commit()
        data = privacy_repository.export_person(s, s.get(Profile, world.trainee))
        got = data["prepared_cases"]
        assert [c["case"] for c in got] == ["GEN-7", "GEN-8"] and got[0]["handed_over_at"] is not None and got[1]["handed_over_at"] is None
        assert set(got[0]) == {"case", "scenario", "level", "mode", "story", "problems", "focus", "package_sha256", "prepared_at", "handed_over_at"}   # nothing personal: no name, no speech
        privacy_repository.delete_person(s, world.trainee)
        s.commit()
    assert count(world.api.engine) == 0
