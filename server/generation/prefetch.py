"""Prepare each person's next generated case while they play (DT-327).

When a case is handed over (or the headset asks to warm up), one more case for the same family, level and mode is built in a background thread and kept in prepared_case; the next request takes it at once
and starts the one after. At most `prepare_ahead` cases wait per person and key, and only one build per key runs at a time in this process. The next case differs from the played history AND from the cases already
handed over or waiting: their fingerprints are excluded and their problem modules count as met (live.rank), so it is not the same problems under a new patient name. A failure is logged and changes nothing: the
person then waits for a live build, as before.
"""
from __future__ import annotations

import logging
import threading
import uuid
from typing import Callable

from sqlalchemy.orm import Session

log = logging.getLogger("procsense.generation")
_running: set[tuple] = set()
_lock = threading.Lock()


def _default_session() -> Session:
    from server.database import get_engine
    engine = get_engine()
    if engine is None:
        raise RuntimeError("database_not_configured")
    return Session(engine)


session_factory: Callable[[], Session] = _default_session
spawn: Callable[[Callable[[], None]], None] = lambda fn: threading.Thread(target=fn, name="prepare-next-case", daemon=True).start()


def exclusions(db: Session, user_id: uuid.UUID) -> tuple[set[str], list[str]]:
    """(fingerprints, problem modules) of the cases handed over or waiting: what the next case must differ from beside the played history."""
    from server.repositories import prepared_cases
    rows = prepared_cases.recent(db, user_id)
    return {r.fingerprint for r in rows if r.fingerprint}, [m for r in rows for m in r.modules]


def build_and_keep(db: Session, user_id: uuid.UUID, pseudonym: str, scenario: str, level: str, mode: str, engine: list[str], extra_exclude: set[str] | None = None, served: bool = False):
    """Builds one case for this person and records it (handed over now when `served`). Returns (offer fields, live.Result); the package is None when no valid case could be made."""
    from server.generation import live, package as package_module
    from server.repositories import generation_history as history_table, prepared_cases, sessions as repository
    import hashlib
    entries = history_table.entries(db, user_id, pseudonym)
    fingerprints, modules = exclusions(db, user_id)
    result = live.build(scenario, level, entries, engine, mode=mode, exclude=fingerprints | (extra_exclude or set()), trainee=pseudonym, recent_modules=modules)
    for rejected in result.rejected:
        log.warning("generated case refused: modules=%s reason=%s", ",".join(rejected["modules"]), rejected["reason"][:400])
    if result.package is None:
        return None, result
    raw = package_module.file_text(result.package).encode("utf-8")
    digest = hashlib.sha256(raw).hexdigest()
    repository.store_package(db, digest, raw, issued=mode == "assessment")
    row = prepared_cases.add(db, user_id, scenario, level, mode, digest, result.package["case"]["id"], result.package["provenance"]["spine"], result.package.get("fingerprint", ""),
                             result.modules, result.focus, served=served)
    prepared_cases.prune(db, user_id)
    db.commit()
    return row, result


def prepare(user_id: uuid.UUID, pseudonym: str, scenario: str, level: str, mode: str, engine: list[str], ahead: int) -> None:
    """Runs in the background: tops the person's waiting cases for this key up to `ahead`."""
    key = (user_id, scenario, level, mode)
    try:
        from server.repositories import prepared_cases
        with session_factory() as db:
            while prepared_cases.waiting(db, user_id, scenario, level, mode) < ahead:
                row, _ = build_and_keep(db, user_id, pseudonym, scenario, level, mode, engine)
                if row is None:
                    log.warning("no case could be prepared ahead for %s %s %s", scenario, level, mode)
                    break
                log.info("case prepared ahead: %s %s %s %s", scenario, level, mode, row.case_id)
    except Exception:          # a background failure must never reach the person; they get a live build instead
        log.exception("preparing the next case failed")
    finally:
        with _lock:
            _running.discard(key)


def schedule(user_id: uuid.UUID, pseudonym: str, scenario: str, level: str, mode: str, engine: list[str], ahead: int) -> bool:
    """Starts a background build for this key unless one is running or `ahead` is 0. True when one was started."""
    if ahead <= 0 or not engine:
        return False
    key = (user_id, scenario, level, mode)
    with _lock:
        if key in _running:
            return False
        _running.add(key)
    spawn(lambda: prepare(user_id, pseudonym, scenario, level, mode, engine, ahead))
    return True
