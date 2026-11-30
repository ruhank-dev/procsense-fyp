"""The one place a language model is called from (p1-backend-s06 gateway client, p1-ai-language-s02, ADR-0010).

    client = OllamaClient()                                         # http://127.0.0.1:11434 (not "localhost": +2 s per request on Windows)
    reply = client.chat("qwen3.5:4b-q4_K_M", system, user, schema=SCHEMA, think=False, timeout=20)
    reply.ok, reply.json, reply.text, reply.digest, reply.latency_ms, reply.error

Everything a caller needs to trust or distrust the answer is in the reply: whether it came, how long it took, which model file answered (the digest), and why it did not come. A model that is down, slow, or
answers with something that is not the JSON asked for gives `ok = False` and an `error` code; the caller then uses its fallback (a template, a pooled package, a pre-rendered line). No exception leaves this
module for an ordinary model failure. The client keeps no prompts and decides nothing: prompts live in prompts/ (prompts.py), validation in the callers.

Options follow ADR-0010: the 4B model for live work and, since ADR-0017, for the offline batch prompts too, thinking off; context 4096 unless a caller asks for more; sampling settings are the model card's non-thinking set.
"""
from __future__ import annotations

import json
import os
import time
from dataclasses import dataclass, field
from datetime import datetime, timezone

import httpx

DEFAULT_URL = "http://127.0.0.1:11434"
LIVE_MODEL = "qwen3.5:4b-q4_K_M"
BATCH_MODEL = "qwen3.5:4b-q4_K_M"                # ADR-0017: the offline "batch" prompts run on the 4B model too (measured equal or better, a sixth of the time); the 9B was retired (ADR-0019)
SAMPLING = {"temperature": 0.7, "top_p": 0.8, "top_k": 20}
ERRORS = ("UNREACHABLE", "TIMEOUT", "HTTP_ERROR", "NOT_JSON", "EMPTY", "MODEL_MISSING")


@dataclass
class Reply:
    ok: bool
    text: str = ""
    json: object = None
    model: str = ""
    digest: str = ""
    latency_ms: int = 0
    prompt_tokens: int = 0
    output_tokens: int = 0
    error: str = ""
    detail: str = ""
    thinking: str = ""
    host_model: str = ""                    # the model name the HOST put in its own reply (`model`), as opposed to `model`, the name that was asked for: the evidence of which model answered
    at: str = field(default_factory=lambda: datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"))


@dataclass(frozen=True)
class Provider:
    """An OpenAI-compatible host that serves the cloud model directly (owner's request after the Quest test of 29 Nov 2026: the voice demonstration on a free key with enough requests a minute)."""
    name: str
    base_url: str
    model: str                      # the host's own name for Gemma 4 31B
    key_env: str                    # the environment variable that holds the key (server/.env; never committed, never logged)
    rpm: int                        # requests a minute this server allows itself on the host (below the host's own limit)
    live_model: str = ""            # the host's model for live work (a spoken command waits for it); "" = `model`. Owner's choice 30 Nov 2026: a fast model live, Gemma 4 31B in the background


# Google AI Studio's free key serves Gemma 4 31B at about 15-30 requests a minute and 1,500+ a day; OpenRouter's free variant at 20 a minute but 50 a day (1,000 after a $10 top-up).
PROVIDERS = {
    "google": Provider("google", "https://generativelanguage.googleapis.com/v1beta/openai", "gemma-4-31b-it", "GOOGLE_AI_API_KEY", 14),
    "openrouter": Provider("openrouter", "https://openrouter.ai/api/v1", "google/gemma-4-31b-it:free", "OPENROUTER_API_KEY", 18),
}


def _env(name: str) -> str:
    """An environment variable, else the same line in server/.env (where the keys live; pydantic reads that file for the settings but does not put it in the environment)."""
    v = os.environ.get(name)
    if v is not None:
        return v.strip()
    env_file = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), ".env")
    try:
        with open(env_file, encoding="utf-8") as fh:
            for line in fh:
                k, sep, val = line.strip().partition("=")
                if sep and k.strip() == name and not line.lstrip().startswith("#"):
                    return val.strip().strip('"').strip("'")
    except OSError:
        pass
    return ""


def cloud_providers() -> list[Provider]:
    """The hosts that answer cloud model names, in order, from CLOUD_PROVIDERS (for example "google,openrouter"); only those with a key. Empty = the Ollama relay (the earlier behaviour)."""
    names = [n.strip().lower() for n in _env("CLOUD_PROVIDERS").split(",") if n.strip()]
    out = []
    for n in names:
        p = PROVIDERS.get(n)
        if p is None or not _env(p.key_env):
            continue
        model = _env(n.upper() + "_MODEL") or p.model
        rpm = int(_env(n.upper() + "_RPM") or p.rpm)
        out.append(Provider(p.name, p.base_url, model, p.key_env, max(1, rpm), _env(n.upper() + "_LIVE_MODEL")))
    return out


class _Pace:
    """At most `rpm` requests in any 60 s window per host. A live request waits up to `wait` seconds for room, then the host is skipped (the next host or the local fallback answers)."""
    _lock = __import__("threading").Lock()
    _sent: dict[str, list[float]] = {}

    @classmethod
    def take(cls, host: str, rpm: int, wait: float) -> bool:
        deadline = time.monotonic() + wait
        while True:
            with cls._lock:
                now = time.monotonic()
                sent = [t for t in cls._sent.get(host, []) if now - t < 60.0]
                if len(sent) < rpm:
                    sent.append(now)
                    cls._sent[host] = sent
                    return True
                cls._sent[host] = sent
                free_at = sent[0] + 60.0
            if free_at > deadline:
                return False
            time.sleep(min(.25, max(0.0, free_at - time.monotonic())))

    @classmethod
    def reset(cls) -> None:
        with cls._lock:
            cls._sent.clear()


def _json_text(content: str) -> str:
    """The JSON object in a reply that wraps it in a code fence or a sentence (hosts without a JSON mode for Gemma)."""
    s = content.strip()
    if s.startswith("```"):
        s = s.split("\n", 1)[1] if "\n" in s else s[3:]
        s = s.rsplit("```", 1)[0]
    a, b = s.find("{"), s.rfind("}")
    return s[a:b + 1] if a >= 0 and b > a else s


class OllamaClient:
    def __init__(self, base_url: str = DEFAULT_URL, transport: httpx.BaseTransport | None = None, default_timeout: float = 30.0, providers: list[Provider] | None = None,
                 provider_transport: httpx.BaseTransport | None = None):
        self.base_url = base_url.rstrip("/")
        self._http = httpx.Client(base_url=self.base_url, transport=transport, timeout=default_timeout)
        self._digests: dict[str, str] = {}
        self.providers = cloud_providers() if providers is None else providers
        self._provider_http = {p.name: httpx.Client(base_url=p.base_url, transport=provider_transport, timeout=default_timeout) for p in self.providers}

    def close(self) -> None:
        self._http.close()
        for h in self._provider_http.values():
            h.close()

    # the cloud model names the routes use (content/ai/model_routes.json) that a configured provider answers
    CLOUD_NAMES = ("gemma4:31b-cloud",)

    # ---- state ------------------------------------------------------------------------------------------
    def models(self) -> dict[str, str]:
        """name -> digest of what is installed; {} when the host does not answer."""
        try:
            r = self._http.get("/api/tags", timeout=5)
            r.raise_for_status()
            self._digests = {m["name"]: m.get("digest", "") for m in r.json().get("models", [])}
        except (httpx.HTTPError, ValueError, KeyError):
            self._digests = {}
            if not self.providers:
                return {}
        if self.providers:                                    # a provider answers the cloud names directly; the digest says which host
            for name in self.CLOUD_NAMES:
                self._digests[name] = "provider:" + ",".join(p.name for p in self.providers)
        # Benchmarks only: cloud models relayed by a signed-in Ollama are not installed locally, so they are not listed by /api/tags. PROCSENSE_RELAY_MODELS="gemma4:31b-cloud,..." names them for the
        # evaluation tools' "is it installed" check; the digest is the word "relay". Unset in production, where a missing model must stay missing.
        for name in filter(None, (n.strip() for n in os.environ.get("PROCSENSE_RELAY_MODELS", "").split(","))):
            self._digests.setdefault(name, "relay")
        return dict(self._digests)

    def health(self) -> dict:
        """What /health reports for the model host: up, the models it holds, and the time the answer took."""
        t = time.monotonic()
        models = self.models()
        return {"up": bool(models), "models": sorted(models), "ms": round((time.monotonic() - t) * 1000)}

    # ---- calls ------------------------------------------------------------------------------------------
    def chat(self, model: str, system: str, user: str, schema: dict | None = None, think: bool = False, timeout: float | None = None, num_predict: int = 400,
             num_ctx: int = 4096, options: dict | None = None, keep_alive: str = "30m", role: str = "batch") -> Reply:
        if self.providers and (model.endswith("-cloud") or ":cloud" in model):
            return self._chat_provider(model, system, user, schema, timeout, num_predict, options, role)
        body = {"model": model, "stream": False, "think": think, "keep_alive": keep_alive,
                "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}],
                "options": {**SAMPLING, "num_predict": num_predict, "num_ctx": num_ctx, **(options or {})}}
        if schema is not None:
            body["format"] = schema
        started = time.monotonic()
        try:
            r = self._http.post("/api/chat", json=body, timeout=timeout)
        except httpx.TimeoutException:
            return Reply(False, model=model, latency_ms=self._ms(started), error="TIMEOUT", detail=f"no answer within {timeout or self._http.timeout.read} s")
        except httpx.HTTPError as e:
            return Reply(False, model=model, latency_ms=self._ms(started), error="UNREACHABLE", detail=type(e).__name__)
        latency = self._ms(started)
        if r.status_code == 404:
            return Reply(False, model=model, latency_ms=latency, error="MODEL_MISSING", detail=r.text[:200])
        if r.status_code >= 400:
            return Reply(False, model=model, latency_ms=latency, error="HTTP_ERROR", detail=f"{r.status_code} {r.text[:200]}")
        try:
            doc = r.json()
            content = (doc.get("message") or {}).get("content", "")
        except ValueError:
            return Reply(False, model=model, latency_ms=latency, error="NOT_JSON", detail="the host's answer is not JSON")
        digest = self._digests.get(model) or self.models().get(model, "")
        reply = Reply(True, text=content, model=model, digest=digest, latency_ms=latency, prompt_tokens=int(doc.get("prompt_eval_count", 0)), output_tokens=int(doc.get("eval_count", 0)),
                      thinking=(doc.get("message") or {}).get("thinking", "") or "", host_model=str(doc.get("model", "") or ""))
        if not content.strip():
            reply.ok, reply.error, reply.detail = False, "EMPTY", "the model returned no text (a thinking model may have used its whole token budget)"
            return reply
        if schema is not None:
            try:
                reply.json = json.loads(content)
            except ValueError:
                reply.ok, reply.error, reply.detail = False, "NOT_JSON", content[:200]
        return reply

    def _chat_provider(self, model: str, system: str, user: str, schema: dict | None, timeout: float | None, num_predict: int, options: dict | None, role: str = "batch") -> Reply:
        """A cloud model name answered by the configured providers in order: the first that has room this minute and answers wins; a refusal (429), an outage or a timeout tries the next.
        The schema is in the prompt already (routing.prompt_for); Gemma has no JSON mode on these hosts, so the JSON is read from the text."""
        sampling = {k: v for k, v in {**SAMPLING, **(options or {})}.items() if k in ("temperature", "top_p")}
        last = Reply(False, model=model, error="UNREACHABLE", detail="no provider had room")
        for p in self.providers:
            if not _Pace.take(p.name, p.rpm, wait=min(2.0, (timeout or 4.0) / 2)):
                last = Reply(False, model=model, error="HTTP_ERROR", detail=f"{p.name}: the {p.rpm} requests a minute this server allows itself are used")
                continue
            host_model = p.live_model if role == "live" and p.live_model else p.model   # live: the fast model; background: Gemma 4 31B
            body = {"model": host_model, "max_tokens": num_predict, **sampling,
                    "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}]}
            headers = {"Authorization": "Bearer " + _env(p.key_env)}
            started = time.monotonic()
            try:
                r = self._provider_http[p.name].post("/chat/completions", json=body, headers=headers, timeout=timeout)
            except httpx.TimeoutException:
                last = Reply(False, model=model, latency_ms=self._ms(started), error="TIMEOUT", detail=f"{p.name}: no answer within {timeout} s")
                continue
            except httpx.HTTPError as e:
                last = Reply(False, model=model, latency_ms=self._ms(started), error="UNREACHABLE", detail=f"{p.name}: {type(e).__name__}")
                continue
            latency = self._ms(started)
            if r.status_code >= 400:                               # the key is never in the detail: only the host's status and the start of its message
                last = Reply(False, model=model, latency_ms=latency, error="HTTP_ERROR", detail=f"{p.name}: {r.status_code} {r.text[:160]}")
                continue
            try:
                doc = r.json()
                content = (doc.get("choices") or [{}])[0].get("message", {}).get("content", "") or ""
                usage = doc.get("usage") or {}
            except (ValueError, AttributeError, IndexError):
                last = Reply(False, model=model, latency_ms=latency, error="NOT_JSON", detail=f"{p.name}: the host's answer is not JSON")
                continue
            reply = Reply(True, text=content, model=model, digest="provider:" + p.name, latency_ms=latency, prompt_tokens=int(usage.get("prompt_tokens", 0) or 0),
                          output_tokens=int(usage.get("completion_tokens", 0) or 0), host_model=p.name + ":" + str(doc.get("model", "") or host_model))
            if not content.strip():
                last = Reply(False, model=model, latency_ms=latency, error="EMPTY", detail=f"{p.name}: no text")
                continue
            if schema is not None:
                try:
                    reply.json = json.loads(_json_text(content))
                except ValueError:
                    reply.ok, reply.error, reply.detail = False, "NOT_JSON", content[:200]
            return reply
        return last

    @staticmethod
    def _ms(started: float) -> int:
        return round((time.monotonic() - started) * 1000)
