"""The trainee-lines route: the trainee's words for the options on the conversation card, written by the live model for this moment. On a real PostgreSQL with a fake model host: good lines come back by
option id, a bad line (a digit, too long) is dropped so the client keeps its written one, a down model or the feature switch off gives no lines and never an error, and a guest is refused."""
from __future__ import annotations

import httpx
import pytest

from server.dialogue import trainee_lines
from server.tests.test_dialogue_team import host, world, cloud  # noqa: F401  (fixtures)

pytestmark = pytest.mark.db

BODY = {"speaking_to": "patient", "patient": "Mrs Khan", "case": "Gallbladder operation", "turns": [{"who": "Mrs Khan", "text": "I'm a bit nervous."}],
        "options": [{"id": "ask_identity", "meaning": "Ask name and date of birth"}, {"id": "ask_allergies", "meaning": "Ask about allergies"}, {"id": "ask:pain", "meaning": "Ask about the pain"}]}


def post(world, body=None):
    return world.api.client.post(f"/dialogue/organisations/{world.org}/trainee-lines", json=body or BODY, headers=world.api.headers(world.me))


def test_good_lines_come_back_by_option_and_a_bad_one_is_dropped(world, cloud):
    world.use(host({"ask_identity": "That's understandable. Could you tell me your full name and date of birth?", "ask_allergies": "Give 500 mg of something.", "ask:pain": "  How is the pain right now?  "}))
    r = post(world)
    assert r.status_code == 200, r.text
    assert r.json()["lines"] == {"ask_identity": "That's understandable. Could you tell me your full name and date of birth?", "ask:pain": "How is the pain right now?"}
    assert r.json()["source"] == "model"


def test_a_down_model_gives_no_lines_and_no_error(world, cloud):
    world.use(host(httpx.Response(503)))
    r = post(world)
    assert r.status_code == 200 and r.json()["lines"] == {} and r.json()["source"] == "fallback"


def test_a_guest_is_refused(world):
    assert world.api.client.post(f"/dialogue/organisations/{world.org}/trainee-lines", json=BODY).status_code in (401, 403)


def test_a_bad_option_id_is_rejected_before_any_model_call(world):
    assert post(world, {**BODY, "options": [{"id": "DROP TABLE", "meaning": "x"}]}).status_code == 422


def test_what_makes_a_line_acceptable():
    assert trainee_lines.acceptable("Do you have any allergies?")
    assert not trainee_lines.acceptable("Take 2 tablets.") and not trainee_lines.acceptable("") and not trainee_lines.acceptable('"Hello"') and not trainee_lines.acceptable("word " * 40)
