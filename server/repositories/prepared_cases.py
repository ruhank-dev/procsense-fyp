"""Generated cases prepared ahead for a person (DT-327). ORM only."""
from __future__ import annotations

import datetime as dt
import uuid

from sqlalchemy import delete, select
from sqlalchemy.orm import Session as DbSession

from server.models.prepared_case import PreparedCase

KEEP = 30          # served rows remembered per person, so the next case differs from what was handed over but not yet played


def add(db: DbSession, user_id: uuid.UUID, scenario: str, level: str, mode: str, package_hash: str, case_id: str, spine: str, fingerprint: str, modules: list[str], focus: list[str],
        served: bool = False) -> PreparedCase:
    row = PreparedCase(user_id=user_id, scenario=scenario, level=level, mode=mode, package_hash=package_hash, case_id=case_id, spine=spine, fingerprint=fingerprint, modules=list(modules), focus=list(focus),
                       served_at=dt.datetime.now(dt.timezone.utc) if served else None)
    db.add(row)
    db.flush()
    return row


def waiting(db: DbSession, user_id: uuid.UUID, scenario: str, level: str, mode: str) -> int:
    return len(db.scalars(select(PreparedCase.id).where(PreparedCase.user_id == user_id, PreparedCase.scenario == scenario, PreparedCase.level == level, PreparedCase.mode == mode,
                                                         PreparedCase.served_at.is_(None))).all())


def take(db: DbSession, user_id: uuid.UUID, scenario: str, level: str, mode: str) -> PreparedCase | None:
    """The oldest waiting case for this family, level and mode, marked as handed over; None when nothing is waiting. Row-locked so two requests never get the same case."""
    row = db.scalars(select(PreparedCase).where(PreparedCase.user_id == user_id, PreparedCase.scenario == scenario, PreparedCase.level == level, PreparedCase.mode == mode,
                                                PreparedCase.served_at.is_(None)).order_by(PreparedCase.created_at).limit(1).with_for_update(skip_locked=True)).first()
    if row is not None:
        row.served_at = dt.datetime.now(dt.timezone.utc)
        db.flush()
    return row


def recent(db: DbSession, user_id: uuid.UUID) -> list[PreparedCase]:
    """Waiting cases and the latest handed-over ones, newest first: what the next case must differ from beside the played history."""
    rows = list(db.scalars(select(PreparedCase).where(PreparedCase.user_id == user_id).order_by(PreparedCase.created_at.desc()).limit(KEEP)))
    return rows


def prune(db: DbSession, user_id: uuid.UUID) -> int:
    """Keeps only the person's newest KEEP handed-over rows (waiting ones are never touched): older ones no longer steer anything (`recent` reads KEEP), so the table does not grow without end. Returns how many went."""
    keep = select(PreparedCase.id).where(PreparedCase.user_id == user_id, PreparedCase.served_at.is_not(None)).order_by(PreparedCase.served_at.desc()).limit(KEEP)
    gone = db.execute(delete(PreparedCase).where(PreparedCase.user_id == user_id, PreparedCase.served_at.is_not(None), PreparedCase.id.not_in(keep.scalar_subquery()))
                      .returning(PreparedCase.id)).all()
    return len(gone)


def exported(db: DbSession, user_id: uuid.UUID) -> list[dict]:
    """For the person's data export: what was prepared for them and when. No name, no text a person said is held here."""
    rows = db.scalars(select(PreparedCase).where(PreparedCase.user_id == user_id).order_by(PreparedCase.created_at))
    return [dict(case=r.case_id, scenario=r.scenario, level=r.level, mode=r.mode, story=r.spine, problems=list(r.modules), focus=list(r.focus), package_sha256=r.package_hash,
                 prepared_at=r.created_at, handed_over_at=r.served_at) for r in rows]


def delete_of(db: DbSession, user_id: uuid.UUID) -> int:
    return len(db.execute(delete(PreparedCase).where(PreparedCase.user_id == user_id).returning(PreparedCase.id)).all())
