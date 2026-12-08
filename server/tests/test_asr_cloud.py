"""DT-328: a host without a recogniser transcribes through the cloud, only when the person's words may go there, and never sends the key anywhere but the provider."""
import io
import json
import wave

import httpx

from server.asr.cloud import CloudAsr, wav_seconds
from server.llm import client as llm_client, routing


def _wav(seconds: float) -> bytes:
    buf = io.BytesIO()
    with wave.open(buf, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(16000)
        w.writeframes(b"\0\0" * int(16000 * seconds))
    return buf.getvalue()


def _google(monkeypatch, approved=True):
    env = {"CLOUD_PROVIDERS": "google", "GOOGLE_AI_API_KEY": "test-key", "CLOUD_TRAINEE_DATA_APPROVED": "1" if approved else "0", "CLOUD_SYNTHETIC_DEPLOYMENT": "0"}
    for k, v in env.items():
        monkeypatch.setenv(k, v)


def test_a_clip_is_transcribed_by_the_cloud_model_with_the_person_s_consent(monkeypatch):
    _google(monkeypatch)
    seen = {}

    def handler(request: httpx.Request) -> httpx.Response:
        seen["auth"] = request.headers["Authorization"]
        seen["body"] = json.loads(request.content)
        return httpx.Response(200, json={"choices": [{"message": {"content": "Do you have any allergies?"}}]})
    asr = CloudAsr(transport=httpx.MockTransport(handler))
    with routing.consent(True):
        r = asr.transcribe(_wav(1.5), 15)
    assert r.ok and r.text == "Do you have any allergies?" and r.duration == 1.5
    assert seen["auth"] == "Bearer test-key"
    part = seen["body"]["messages"][1]["content"][1]
    assert part["type"] == "input_audio" and part["input_audio"]["format"] == "wav"


def test_no_consent_no_key_too_long_or_not_wav_means_no_cloud_call(monkeypatch):
    calls = []
    asr = CloudAsr(transport=httpx.MockTransport(lambda r: calls.append(r) or httpx.Response(200, json={})))
    _google(monkeypatch)
    with routing.consent(False):
        assert asr.transcribe(_wav(1), 15).error == "ASR_UNAVAILABLE"           # the person did not agree to cloud processing
    _google(monkeypatch, approved=False)
    with routing.consent(True):
        assert asr.transcribe(_wav(1), 15).error == "ASR_UNAVAILABLE"           # the operator has not approved trainee data in the cloud
    _google(monkeypatch)
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "")
    with routing.consent(True):
        assert asr.transcribe(_wav(1), 15).error == "ASR_UNAVAILABLE"           # no key
    monkeypatch.setenv("GOOGLE_AI_API_KEY", "test-key")
    with routing.consent(True):
        assert asr.transcribe(_wav(16), 15).error == "CLIP_TOO_LONG"
        assert asr.transcribe(b"OggS....", 15).error == "BAD_AUDIO"
    assert calls == []
    assert wav_seconds(b"nope") is None and llm_client._env("GOOGLE_AI_API_KEY") == "test-key"


def test_a_provider_failure_is_a_fallback_not_an_error(monkeypatch):
    _google(monkeypatch)
    asr = CloudAsr(transport=httpx.MockTransport(lambda r: httpx.Response(429, json={})))
    with routing.consent(True):
        r = asr.transcribe(_wav(1), 15)
    assert not r.ok and r.error == "ASR_UNAVAILABLE"
