"""Database access for sessions and generated scenario packages (ORM only)."""
from __future__ import annotations

import gzip
import uuid

from sqlalchemy import select, update
from sqlalchemy.dialects.postgresql import insert
from sqlalchemy.orm import Session as DbSession

from server.models.sessions import ScenarioPackage, Session
from server.sessionfile import ParsedSession


def get_session_row(db: DbSession, session_id: uuid.UUID) -> Session | None:
    return db.get(Session, session_id)


def insert_session(db: DbSession, parsed: ParsedSession, organisation_id: uuid.UUID, user_id: uuid.UUID) -> bool:
    """Stores a session. Returns False when a session with this id already exists (the primary key decides, so two uploads racing cannot both win)."""
    h = parsed.header
    values = dict(
        id=h.session_id, organisation_id=organisation_id, user_id=user_id, case_id=h.case, mode=h.mode, seed=h.seed, content_version=h.content_version, engine_version=h.engine_version,
        scenario_package_hash=h.scenario_package_hash or "", log_hash=h.log_hash, header_line=parsed.header_line, log_entries=len(parsed.entries), ended_step=parsed.entries[-1].step,
        log_gz=gzip.compress(parsed.log_text.encode("utf-8"), compresslevel=6, mtime=0),
    )
    # RETURNING tells us whether this statement inserted the row (an ORM-level insert does not report a row count)
    inserted = db.execute(insert(Session).values(**values).on_conflict_do_nothing(index_elements=["id"]).returning(Session.id)).scalar_one_or_none()
    return inserted is not None


def package_exists(db: DbSession, package_hash: str) -> bool:
    return db.scalar(select(ScenarioPackage.hash).where(ScenarioPackage.hash == package_hash)) is not None


def get_package(db: DbSession, package_hash: str) -> bytes | None:
    """The stored bytes of a package, or None."""
    blob = db.scalar(select(ScenarioPackage.package_gz).where(ScenarioPackage.hash == package_hash))
    return gzip.decompress(blob) if blob is not None else None


def package_issued(db: DbSession, package_hash: str) -> bool:
    """True for a package this service built itself."""
    return db.scalar(select(ScenarioPackage.issued).where(ScenarioPackage.hash == package_hash)) is True


def store_package(db: DbSession, package_hash: str, raw: bytes, issued: bool = False) -> bool:
    """Stores a package once. Returns False when it was already there. `issued` is set only by the service's own generator for an assessment case, never for a headset's upload."""
    inserted = db.execute(insert(ScenarioPackage).values(hash=package_hash, package_gz=gzip.compress(raw, compresslevel=6, mtime=0), size_bytes=len(raw), issued=issued)
                          .on_conflict_do_nothing(index_elements=["hash"]).returning(ScenarioPackage.hash)).scalar_one_or_none()
    if inserted is None and issued:
        db.execute(update(ScenarioPackage).where(ScenarioPackage.hash == package_hash).values(issued=True))
    return inserted is not None
