"""DB_AUTO_MIGRATE: creates the schema on an empty database, changes nothing the second time, keeps the records, survives two starts at once, and refuses a remote database by accident."""
from __future__ import annotations

import uuid
from concurrent.futures import ThreadPoolExecutor

import pytest
from sqlalchemy import func, inspect, select
from sqlalchemy.orm import Session

from server import database_setup
from server.config import Settings
from server.models.accounts import Organisation


def _settings(**values) -> Settings:
    return Settings(_env_file=None, **values)


def test_it_does_nothing_when_off():
    database_setup.auto_migrate(_settings(db_auto_migrate=False, database_url="postgresql://u:p@db.example.com:5432/x"))


def test_a_remote_database_needs_db_env_hosted_and_a_session_connection():
    remote = "postgresql://u:p@db.example.com:5432/x"
    with pytest.raises(database_setup.MigrationRefused, match="DB_ENV=hosted"):
        database_setup.target(_settings(database_url=remote))
    assert database_setup.target(_settings(database_url=remote, db_env="hosted"))
    with pytest.raises(database_setup.MigrationRefused, match="session connection"):
        database_setup.target(_settings(database_url="postgresql://u:p@db.example.com:6543/x", db_env="hosted"))
    with pytest.raises(database_setup.MigrationRefused):
        database_setup.target(_settings(database_url=""))


def test_an_empty_database_is_set_up_once_and_the_records_are_kept(clean_database, db_url):
    settings = _settings(db_auto_migrate=True, database_url=db_url)
    with ThreadPoolExecutor(2) as pair:                      # two services starting at the same moment
        list(pair.map(database_setup.auto_migrate, [settings, settings]))
    tables = set(inspect(clean_database).get_table_names())
    assert {"profile", "session", "generation_history", "scenario_package", "alembic_version"} <= tables
    with Session(clean_database) as s:
        s.add(Organisation(id=uuid.uuid4(), name="Kept", slug="kept"))
        s.commit()
    database_setup.auto_migrate(settings)                    # a restart or a new deployment
    with Session(clean_database) as s:
        assert s.scalar(select(func.count()).select_from(Organisation)) == 1
