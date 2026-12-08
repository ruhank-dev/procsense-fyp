"""Sign-up: off by default (invitation only); when the operator names an organisation, a new account joins it as a trainee, once, and sees only its own history."""
from __future__ import annotations

import uuid

from server import config
from server.repositories import accounts

EMAIL = "new.person@example.test"


def _organisation(api) -> uuid.UUID:
    return api.seed(lambda s: accounts.create_organisation(s, "Open Practice", "open-practice").id)


def test_a_new_account_has_no_organisation_unless_the_operator_allows_it(api):
    _organisation(api)
    assert api.client.get("/me", headers=api.headers(uuid.uuid4(), EMAIL)).json()["memberships"] == []
    assert api.client.get("/config.json").json()["self_registration"] is False


def test_a_new_account_joins_as_a_trainee_once_and_a_switched_off_member_is_not_re_added(api, monkeypatch):
    org = _organisation(api)
    monkeypatch.setenv("SELF_REGISTRATION_ORGANISATION", "open-practice")
    config.get_settings.cache_clear()
    user = uuid.uuid4()
    headers = api.headers(user, EMAIL)
    for _ in range(2):
        memberships = api.client.get("/me", headers=headers).json()["memberships"]
        assert [(m["organisation_id"], m["role"], m["status"]) for m in memberships] == [(str(org), "trainee", "active")]
    assert api.client.get("/config.json").json()["self_registration"] is True
    api.seed(lambda s: accounts.set_member(s, org, user, None, "deactivated"))
    assert [m["status"] for m in api.client.get("/me", headers=headers).json()["memberships"]] == ["deactivated"]
