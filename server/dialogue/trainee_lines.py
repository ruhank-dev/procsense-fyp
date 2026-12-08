"""The trainee's own words for each option on the conversation card, written by the live model for this moment (case, person spoken to, recent turns), in one call for all the options.

Lines only say what the option means: a line with a digit, too many words, quotation marks or nothing in it is dropped, and the client then keeps its own written line for that option. Nothing here decides an
action or a score: the option chosen is still the catalogue's action, applied by the engine."""
from __future__ import annotations

import re

try:
    from llm import gateway
except ImportError:
    from server.llm import gateway

MAX_WORDS = 34


def acceptable(text: object) -> bool:
    if not isinstance(text, str):
        return False
    t = text.strip()
    return bool(t) and len(t.split()) <= MAX_WORDS and not re.search(r"\d", t) and '"' not in t and "*" not in t and "[" not in t


def write(client, speaking_to: str, patient: str, case: str, turns: list[dict], options: list[dict], model: str | None = None, timeout: float | None = None) -> tuple[dict[str, str], dict]:
    """Returns (lines by option id, audit). Empty lines when there is no model or it failed."""
    if client is None or not options:
        return {}, {"error": "NO_MODEL"}
    ids = [o["id"] for o in options]
    schema = {"type": "object", "additionalProperties": False, "required": ids, "properties": {i: {"type": "string"} for i in ids}}
    variables = {"speaking_to": speaking_to or "patient", "patient": patient or "(not given)", "case": case or "(not given)",
                 "turns": "\n".join(f"{t.get('who', '?')}: {t.get('text', '')}" for t in turns[-8:]) or "(none: this is the start of the conversation)",
                 "options": "\n".join(f"{o['id']}: {o['meaning']}" for o in options)}
    r = gateway.run(client, "dialogue.trainee_lines", variables, schema=schema, model=model, timeout=timeout, retries=0, task="dialogue_trainee_lines")
    if not r.ok or not isinstance(r.value, dict):
        return {}, r.audit
    return {i: r.value[i].strip() for i in ids if acceptable(r.value.get(i))}, r.audit
