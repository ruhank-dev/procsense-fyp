"""A generated case prepared ahead for one person (DT-327): built in the background while they play, handed over at once when they ask for the next case.

A row names the stored package (scenario_package, by hash), the family, level and mode it was built for, its fingerprint and problem modules (so the next case prepared differs from it as well as from what was played),
and when it was handed over. It belongs to the person: it is deleted with them. No name, no text a person said.
"""
from __future__ import annotations

import datetime as dt
import uuid

from sqlalchemy import DateTime, ForeignKey, Index, String, func
from sqlalchemy.dialects.postgresql import JSONB, UUID
from sqlalchemy.orm import Mapped, mapped_column

from server.database import Base


class PreparedCase(Base):
    __tablename__ = "prepared_case"
    __table_args__ = (Index("ix_prepared_case_user_key", "user_id", "scenario", "level", "mode", "served_at"),)

    id: Mapped[uuid.UUID] = mapped_column(UUID(as_uuid=True), primary_key=True, default=uuid.uuid4)
    user_id: Mapped[uuid.UUID] = mapped_column(ForeignKey("profile.user_id"), nullable=False)
    scenario: Mapped[str] = mapped_column(String(8), nullable=False)
    level: Mapped[str] = mapped_column(String(16), nullable=False)
    mode: Mapped[str] = mapped_column(String(16), nullable=False)
    package_hash: Mapped[str] = mapped_column(ForeignKey("scenario_package.hash"), nullable=False)
    case_id: Mapped[str] = mapped_column(String(64), nullable=False)
    spine: Mapped[str] = mapped_column(String(64), nullable=False, default="")
    fingerprint: Mapped[str] = mapped_column(String(128), nullable=False, default="")
    modules: Mapped[list] = mapped_column(JSONB, nullable=False, default=list)
    focus: Mapped[list] = mapped_column(JSONB, nullable=False, default=list)
    created_at: Mapped[dt.datetime] = mapped_column(DateTime(timezone=True), server_default=func.now(), nullable=False)
    served_at: Mapped[dt.datetime | None] = mapped_column(DateTime(timezone=True), nullable=True)
