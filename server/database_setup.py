"""Optional migration at start (DB_AUTO_MIGRATE=true): brings the configured database up to this code's schema and changes nothing when it is already there.

Safe to start twice: a PostgreSQL advisory lock lets one process migrate while the others wait, and PostgreSQL runs each migration in a transaction. Migrations only add; nothing here drops or resets a table.
A database on another computer is migrated only when DB_ENV=hosted says so, so a laptop on a feature branch cannot change the team's database by accident.
"""
from __future__ import annotations

import logging
from pathlib import Path
from urllib.parse import urlsplit

from alembic import command
from alembic.config import Config
from sqlalchemy import create_engine, func, pool, select

from server.config import TRANSACTION_POOLER_PORT, Settings

log = logging.getLogger("procsense.database")
LOCAL_HOSTS = {"localhost", "127.0.0.1", "::1", "host.docker.internal"}
LOCK = 0x50726F6353656E73 % (2**62)   # any fixed number: the name of the migration lock


class MigrationRefused(RuntimeError):
    pass


def target(settings: Settings) -> str:
    """The address to migrate (never printed: it holds the password)."""
    url = settings.migration_database_url.get_secret_value() or settings.database_url.get_secret_value()
    if not url:
        raise MigrationRefused("DB_AUTO_MIGRATE is on but neither MIGRATION_DATABASE_URL nor DATABASE_URL is set")
    parts = urlsplit(url)
    if parts.port == TRANSACTION_POOLER_PORT:
        raise MigrationRefused("migrations need a session connection: set MIGRATION_DATABASE_URL (port 5432)")
    if parts.hostname not in LOCAL_HOSTS and settings.db_env != "hosted":
        raise MigrationRefused("the database is not on this computer: set DB_ENV=hosted if you mean to migrate the hosted database, or DB_AUTO_MIGRATE=false")
    return url


def upgrade(url: str) -> None:
    config = Config(str(Path(__file__).resolve().parent / "alembic.ini"))
    config.set_main_option("sqlalchemy.url", url.replace("%", "%%"))
    engine = create_engine(url, poolclass=pool.NullPool, connect_args={"prepare_threshold": None, "connect_timeout": 15}, isolation_level="AUTOCOMMIT")
    with engine.connect() as lock:
        lock.execute(select(func.pg_advisory_lock(LOCK)))
        try:
            command.upgrade(config, "head")
        finally:
            lock.execute(select(func.pg_advisory_unlock(LOCK)))
    engine.dispose()


def auto_migrate(settings: Settings) -> None:
    """Does nothing unless DB_AUTO_MIGRATE is on. A failure stops the service from starting: running on a half-known schema is worse than not running."""
    if not settings.db_auto_migrate:
        return
    upgrade(target(settings))
    log.info("database schema is up to date (DB_ENV=%s)", settings.db_env)
