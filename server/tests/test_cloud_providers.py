"""The cloud model answered directly by an OpenAI-compatible host (Google AI Studio, OpenRouter) for the voice demonstration (owner's request after the Quest test of 29 Nov 2026).
No network: httpx.MockTransport stands in for the hosts. The key is read from the environment and only ever travels in the Authorization header."""
from __future__ import annotations

import json

import httpx
import pytest

from server.llm import client as client_mod

SCHEMA = {"type": "object", "properties": {"verb": {"type": "string"}}, "required": ["verb"]}


@pytest.fixture(autouse=True)
def _fresh(monkeypatch):
    client_mod._Pace.reset()
    for name in ("CLOUD_PROVIDERS", "GOOGLE_AI_API_KEY", "OPENROUTER_API_KEY", "GOOGLE_MODEL", "OPENROUTER_MODEL", "GOOGLE_RPM", "OPENROUTER_RPM", "GOOGLE_LIVE_MODEL", "OPENROUTER_LIVE_MODEL"):
        monkeypatch.setenv(name, "")          # set, so the real server/.env is not read
    yield
    client_mod._Pace.reset()


def _providers(*names, rpm=10):
    return [client_mod.Provider(n, client_mod.PROVIDERS[n].base_url, client_mod.PROVIDERS[n].model, client_mod.PROVIDERS[n].key_env, rpm) for n in names]


def _answer(content: str, status: int = 200):
    def handler(request: httpx.Request) -> httpx.Response:
        if status != 200:
            return httpx.Response(status, text="rate limited")
        return httpx.Response(200, json={"model": "gemma-4-31b-it", "choices": [{"message": {"content": content}}], "usage": {"prompt_tokens": 12, "completion_tokens": 5}})
    return handler


def test_providers_come_from_the_environment_in_order_and_only_with_a_key(monkeypatch):
    monkeypatch.setenv("CLOUD_PROVIDERS", "google,openrouter")
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "g-key")
    assert [p.name for p in client_mod.cloud_providers()] == ["google"], "OpenRouter has no key"
    monkeypatch.setenv("OPENROUTER_API_KEY", "o-key")
    monkeypatch.setenv("OPENROUTER_RPM", "5")
    ps = client_mod.cloud_providers()
    assert [p.name for p in ps] == ["google", "openrouter"]
    assert ps[0].model == "gemma-4-31b-it" and ps[1].model == "google/gemma-4-31b-it:free" and ps[1].rpm == 5


def test_a_cloud_name_is_answered_by_the_provider_with_the_key_in_the_header_and_the_json_read_from_the_text(monkeypatch):
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "secret-g")
    seen = {}

    def handler(request: httpx.Request) -> httpx.Response:
        seen["auth"] = request.headers.get("Authorization")
        seen["body"] = json.loads(request.content)
        seen["url"] = str(request.url)
        return _answer('```json\n{"verb": "measure_nibp"}\n```')(request)

    c = client_mod.OllamaClient(providers=_providers("google"), provider_transport=httpx.MockTransport(handler))
    r = c.chat("gemma4:31b-cloud", "system", "measure the blood pressure", schema=SCHEMA, timeout=4)
    assert r.ok and r.json == {"verb": "measure_nibp"}
    assert seen["auth"] == "Bearer secret-g"
    assert seen["body"]["model"] == "gemma-4-31b-it" and "response_format" not in seen["body"]
    assert seen["url"].endswith("/chat/completions")
    assert r.digest == "provider:google" and "secret" not in r.detail and r.prompt_tokens == 12


def test_a_refusal_moves_on_to_the_next_provider(monkeypatch):
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "g"); monkeypatch.setenv("OPENROUTER_API_KEY", "o")

    def handler(request: httpx.Request) -> httpx.Response:
        if "googleapis" in str(request.url):
            return httpx.Response(429, text="quota")
        return _answer('{"verb": "ask_allergies"}')(request)

    c = client_mod.OllamaClient(providers=_providers("google", "openrouter"), provider_transport=httpx.MockTransport(handler))
    r = c.chat("gemma4:31b-cloud", "s", "u", schema=SCHEMA, timeout=4)
    assert r.ok and r.digest == "provider:openrouter" and r.json["verb"] == "ask_allergies"


def test_every_provider_failing_is_an_ordinary_failure_for_the_fallback(monkeypatch):
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "g")
    c = client_mod.OllamaClient(providers=_providers("google"), provider_transport=httpx.MockTransport(_answer("", status=503)))
    r = c.chat("gemma4:31b-cloud", "s", "u", timeout=4)
    assert not r.ok and r.error == "HTTP_ERROR" and "503" in r.detail


def test_the_server_keeps_under_the_requests_a_minute_it_allows_itself(monkeypatch):
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "g")
    c = client_mod.OllamaClient(providers=_providers("google", rpm=3), provider_transport=httpx.MockTransport(_answer('{"verb": "x"}')))
    results = [c.chat("gemma4:31b-cloud", "s", "u", schema=SCHEMA, timeout=0.2) for _ in range(4)]
    assert [r.ok for r in results] == [True, True, True, False], "the fourth in the same minute is not sent: the local fallback answers it"
    assert "requests a minute" in results[3].detail


def test_local_models_still_go_to_ollama_and_cloud_names_are_listed_when_a_provider_is_set(monkeypatch):
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "g")

    def ollama(request: httpx.Request) -> httpx.Response:
        if request.url.path == "/api/tags":
            return httpx.Response(200, json={"models": [{"name": "qwen3.5:4b-q4_K_M", "digest": "abc"}]})
        return httpx.Response(200, json={"model": "qwen3.5:4b-q4_K_M", "message": {"content": "hello"}})

    c = client_mod.OllamaClient(transport=httpx.MockTransport(ollama), providers=_providers("google"), provider_transport=httpx.MockTransport(_answer("never")))
    assert c.chat("qwen3.5:4b-q4_K_M", "s", "u").text == "hello"
    models = c.models()
    assert models["gemma4:31b-cloud"] == "provider:google" and models["qwen3.5:4b-q4_K_M"] == "abc"


def test_without_providers_nothing_changes():
    c = client_mod.OllamaClient(providers=[])
    assert c.providers == []


def test_live_work_uses_the_fast_model_and_background_work_gemma(monkeypatch):
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "g")
    seen = []

    def handler(request: httpx.Request) -> httpx.Response:
        seen.append(json.loads(request.content)["model"])
        return _answer('{"verb": "x"}')(request)

    p = client_mod.Provider("google", client_mod.PROVIDERS["google"].base_url, "gemma-4-31b-it", "GOOGLE_AI_API_KEY", 10, "gemini-3.5-flash-lite")
    c = client_mod.OllamaClient(providers=[p], provider_transport=httpx.MockTransport(handler))
    assert c.chat("gemma4:31b-cloud", "s", "u", schema=SCHEMA, timeout=4, role="live").ok
    assert c.chat("gemma4:31b-cloud", "s", "u", schema=SCHEMA, timeout=4).ok
    assert seen == ["gemini-3.5-flash-lite", "gemma-4-31b-it"]


def test_the_live_model_comes_from_the_environment(monkeypatch):
    monkeypatch.setenv("CLOUD_PROVIDERS", "google")
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "g")
    monkeypatch.setenv("GOOGLE_LIVE_MODEL", "gemini-3.5-flash-lite")
    p = client_mod.cloud_providers()[0]
    assert p.live_model == "gemini-3.5-flash-lite" and p.model == "gemma-4-31b-it"
