"""The ProcSense service. This file only creates the app and includes the routers (INSTRUCTIONS §4b)."""
from __future__ import annotations

import logging
import os
import threading
from contextlib import asynccontextmanager

from fastapi import FastAPI
from fastapi.staticfiles import StaticFiles

from server import database, database_setup, logging_setup
from server.config import get_settings
from server.lan.notices import get_hub
from server.middleware.lan_pairing import LanPairing
from server.middleware.audit import AuditMiddleware, get_writer
from server.middleware.security_headers import SecurityHeaders
from server.routers import ai_audit, ai_gateway, asr, content, debrief, evaluate, dialogue, orders, speech_action, tts, dashboard, device_auth, export, headset_ws, health, internal, me, organisations, pairing, pages, privacy, scenario_packages, sessions


def _sweep_on_start() -> None:
    """When the service wakes (the free host sleeps), anything left pending is picked up in the background."""
    from server.verification.worker import get_runner, verify_pending
    if get_runner() is None:
        return
    try:
        verify_pending(get_settings().verify_batch)
    except Exception:
        logging.getLogger("procsense.verification").exception("the sweep at start failed")


def _warm_asr() -> None:
    """Quest test 8 Dec 2026: the recogniser loads on first use (9 s on the laptop's CPU), past the headset's 6 s budget, so the first Talk after a start always timed out. The laptop loads it at start."""
    svc = asr.get_asr()
    if not svc.available():
        return
    try:
        svc._load()
    except Exception:
        logging.getLogger("procsense.asr").exception("loading the recogniser at start failed")


@asynccontextmanager
async def lifespan(app: FastAPI):
    database_setup.auto_migrate(get_settings())
    threading.Thread(target=_sweep_on_start, name="verify-sweep", daemon=True).start()
    if os.environ.get("ASR_WARM_AT_START") == "1":   # set by `task demo-laptop` only: tests that start the server must not load the real recogniser
        threading.Thread(target=_warm_asr, name="asr-warm", daemon=True).start()
    yield
    get_hub().shutdown()    # a headset with the optional socket open hears that the laptop is stopping (P3-NET-12)
    get_writer().flush(5)   # the AI audit rows still waiting are written before the connection closes
    engine = database.get_engine()
    if engine is not None:
        engine.dispose()


def create_app() -> FastAPI:
    logging_setup.install()
    app = FastAPI(title="ProcSense service", version="0.1.0", lifespan=lifespan)
    app.include_router(health.router)
    app.include_router(me.router)
    app.include_router(device_auth.router)
    app.include_router(privacy.router)
    app.include_router(organisations.router)
    app.include_router(sessions.router)
    app.include_router(dashboard.router)
    app.include_router(export.router)
    app.include_router(ai_audit.router)
    app.include_router(ai_gateway.router)
    app.include_router(ai_gateway.health_router)
    app.include_router(asr.router)
    app.include_router(tts.router)
    app.include_router(evaluate.router)
    app.include_router(orders.router)
    app.include_router(dialogue.router)
    app.include_router(speech_action.router)
    app.include_router(debrief.router)
    app.include_router(scenario_packages.router)
    app.include_router(content.router)
    app.include_router(internal.router)
    app.include_router(pairing.router)
    app.include_router(headset_ws.router)
    app.include_router(pages.router)
    app.mount("/static", StaticFiles(directory=pages.STATIC), name="static")
    app.add_middleware(AuditMiddleware)
    app.add_middleware(LanPairing)
    app.add_middleware(SecurityHeaders)
    return app


app = create_app()
