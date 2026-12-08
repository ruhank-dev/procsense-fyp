"""Speech recognition in the cloud for a host without a recogniser (DT-328): the free hosted service has no GPU and no faster-whisper, so a clip is transcribed by a Gemini model through the same Google AI Studio
key the voice already uses (CLOUD_PROVIDERS=google, GOOGLE_AI_API_KEY). Used only when faster-whisper is missing, and only when this person's words may go to the cloud (routing.trainee_cloud_allowed: a synthetic
deployment, or the operator's approval plus the person's own cloud consent). The clip must be a WAV (the headset records WAV), at most MAX_SECONDS long. The model returns the words only; there are no word
timings and no log-probability, so `low_confidence` is set only for an empty answer. The key is never logged or returned.
"""
from __future__ import annotations

import base64
import io
import time
import wave

import httpx

try:
    from llm import client as llm_client, routing
except ImportError:
    from server.llm import client as llm_client, routing

DEFAULT_MODEL = "gemini-flash-lite-latest"
PROMPT = ("You transcribe short spoken instructions and questions from a doctor or nurse in a pre-operative ward (English). Reply with exactly the words spoken, nothing else: no quotes, no notes, no "
          "translation. Keep medical terms, drug names, numbers and units as spoken. If nothing intelligible is said, reply with an empty line.")


def wav_seconds(audio: bytes) -> float | None:
    """The length of a WAV clip, or None when it is not a WAV."""
    if audio[:4] != b"RIFF" or audio[8:12] != b"WAVE":
        return None
    try:
        with wave.open(io.BytesIO(audio)) as w:
            return w.getnframes() / float(w.getframerate() or 1)
    except (wave.Error, EOFError):
        return None


class CloudAsr:
    def __init__(self, transport: httpx.BaseTransport | None = None, timeout: float = 20.0):
        self._transport = transport
        self._timeout = timeout

    def provider(self):
        return next((p for p in llm_client.cloud_providers() if p.name == "google"), None)

    def ready(self) -> bool:
        """A key is configured and this person's words may go to the cloud now."""
        return self.provider() is not None and routing.trainee_cloud_allowed()

    @property
    def model_name(self) -> str:
        return llm_client._env("GOOGLE_ASR_MODEL") or DEFAULT_MODEL

    def transcribe(self, audio: bytes, max_seconds: float):
        from server.asr.service import AsrResult
        p = self.provider()
        if p is None or not routing.trainee_cloud_allowed():
            return AsrResult(False, error="ASR_UNAVAILABLE")
        duration = wav_seconds(audio)
        if duration is None:
            return AsrResult(False, error="BAD_AUDIO")
        if duration > max_seconds:
            return AsrResult(False, duration=duration, error="CLIP_TOO_LONG")
        body = {"model": self.model_name, "temperature": 0, "max_tokens": 200,
                "messages": [{"role": "system", "content": PROMPT},
                             {"role": "user", "content": [{"type": "text", "text": "Transcribe this clip."},
                                                          {"type": "input_audio", "input_audio": {"data": base64.b64encode(audio).decode("ascii"), "format": "wav"}}]}]}
        t = time.monotonic()
        try:
            with httpx.Client(base_url=p.base_url, transport=self._transport, timeout=self._timeout) as http:
                r = http.post("/chat/completions", json=body, headers={"Authorization": "Bearer " + llm_client._env(p.key_env)})
            if r.status_code != 200:
                return AsrResult(False, duration=round(duration, 2), error="ASR_UNAVAILABLE")
            text = (r.json()["choices"][0]["message"].get("content") or "").strip().strip('"').strip()
        except (httpx.HTTPError, ValueError, KeyError, IndexError, TypeError):
            return AsrResult(False, duration=round(duration, 2), error="ASR_UNAVAILABLE")
        return AsrResult(bool(text), text, [], 0.0, not text, round(time.monotonic() - t, 2), round(duration, 2), "" if text else "NO_SPEECH")
