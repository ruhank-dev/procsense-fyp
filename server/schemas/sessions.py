"""Reply shapes for session upload and scenario packages."""
from __future__ import annotations

import datetime as dt
import uuid
from typing import Literal

from pydantic import BaseModel, Field


class SessionStatus(BaseModel):
    session_id: uuid.UUID
    status: Literal["pending", "verified", "rejected", "unverifiable"]
    reject_reason: str = ""
    case_id: str
    mode: Literal["practice", "assessment"]
    log_entries: int
    received_at: dt.datetime
    end_state: str | None = None
    result: str | None = None
    process_score: float | None = None


class UploadReply(BaseModel):
    outcome: Literal["accepted", "already_stored"]
    session: SessionStatus
    status_url: str


class PackageRequest(BaseModel):
    """What the headset asks for: a pre-generated package for a scenario family and level. The lists name stories the trainee has already met."""
    scenario: Literal["S1", "S2"]
    level: Literal["beginner", "advanced"]
    exclude_spines: list[str] = []
    exclude_fingerprints: list[str] = []
    mode: Literal["practice", "assessment"] = "practice"   # assessment (quiz) gets no step guidance with the case
    session_id: str = Field(default="", max_length=64)   # the session whose optional headset socket is told how generation goes (P3-NET-12); empty = nobody is told


class PackageOffer(BaseModel):
    package_hash: str
    scenario: str
    level: str
    case_id: str
    spine: str
    focus: list[str] = []   # the weak areas the case was chosen for, in words (empty when the history shows none)


class PrepareReply(BaseModel):
    waiting: int          # cases already prepared for this family, level and mode
    started: bool         # a background build was started now


class PackageReply(BaseModel):
    package_hash: str
    outcome: Literal["stored", "already_stored"]
