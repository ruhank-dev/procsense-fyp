"""Request and response of `POST /dialogue/organisations/{id}/trainee-lines`: the trainee's words for the options on the conversation card, written for this moment of the conversation."""
from __future__ import annotations

from pydantic import BaseModel, Field


class TraineeOption(BaseModel):
    id: str = Field(min_length=1, max_length=48, pattern=r"^[a-z0-9_:]+$")      # the verb (or verb:topic) the line is for
    meaning: str = Field(min_length=1, max_length=120)                            # the option's label on the card: what the line must say


class TurnIn(BaseModel):
    who: str = Field(max_length=40)
    text: str = Field(max_length=400)


class TraineeLinesIn(BaseModel):
    speaking_to: str = Field(default="patient", max_length=24)
    patient: str = Field(default="", max_length=80)                               # the title and surname shown on the wristband
    case: str = Field(default="", max_length=600)
    turns: list[TurnIn] = Field(default_factory=list, max_length=12)
    options: list[TraineeOption] = Field(min_length=1, max_length=12)


class TraineeLinesOut(BaseModel):
    lines: dict[str, str]                                                          # option id -> the words; an option the model answered badly for is left out (the client keeps its written line)
    source: str = "model"                                                          # model | fallback
    model: str = ""
    ms: int = 0
