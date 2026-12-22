"""VitalLink AI service (FastAPI).

Run:  uvicorn app.main:create_app --factory --port 8000 --env-file .env
Docs: http://localhost:8000/docs

The service ANALYZES only. It never creates alerts and never publishes hardware commands: it sends the
measurement + assessment to the backend, which owns alerts (docs/04).
"""
from __future__ import annotations

import asyncio
import hmac
import logging
from contextlib import asynccontextmanager
from datetime import datetime
from typing import Callable

import httpx
from fastapi import Depends, FastAPI, Header, HTTPException, Response

from .adapters import create_adapter
from .backend_client import BackendClient, Outbox
from .buffer import ReadingBuffer
from .card import ModelCard
from .config import Settings
from .pipeline import Pipeline
from .schemas import AssessmentOut, IngestResult, MeasurementIn
from .units import UnitError

log = logging.getLogger("vitalink.ai")


def create_app(
    settings: Settings | None = None,
    *,
    transport: httpx.AsyncBaseTransport | None = None,
    now: Callable[[], datetime] | None = None,
) -> FastAPI:
    settings = settings or Settings.from_env()
    card = ModelCard.load(settings.model_card_path)
    adapter = create_adapter(card)
    client = BackendClient(
        settings.backend_base_url,
        settings.backend_api_key,
        verify_tls=settings.backend_verify_tls,
        backoff_base=settings.backend_backoff_seconds,
        transport=transport,
    )
    outbox = Outbox(settings.outbox_path, settings.dead_letter_path)
    kwargs = {"now": now} if now else {}
    pipeline = Pipeline(card, adapter, ReadingBuffer(max_len=max(500, card.window_size * 5)), client, outbox, **kwargs)

    @asynccontextmanager
    async def lifespan(_: FastAPI):
        if not settings.intake_api_key:
            log.warning("INTAKE_API_KEY is empty: /ingest and /predict are open (local development only)")
        task = None
        if settings.outbox_replay_seconds:
            async def replay() -> None:
                while True:
                    await asyncio.sleep(settings.outbox_replay_seconds)
                    try:
                        await pipeline.drain_outbox()
                    except Exception:  # keep the loop alive
                        log.exception("outbox replay failed")
            task = asyncio.create_task(replay())
        yield
        if task:
            task.cancel()
        await client.aclose()

    app = FastAPI(title="VitalLink AI Service", version="0.1.0", lifespan=lifespan)
    app.state.pipeline = pipeline
    app.state.card = card

    def require_key(x_api_key: str | None = Header(default=None)) -> None:
        expected = settings.intake_api_key
        if expected and not hmac.compare_digest(x_api_key or "", expected):
            raise HTTPException(status_code=401, detail={"errorCode": "ACCESS_DENIED", "message": "invalid API key"})

    def unit_problem(exc: UnitError) -> HTTPException:
        return HTTPException(status_code=422, detail={"errorCode": "UNIT_NOT_SUPPORTED", "message": str(exc)})

    @app.get("/health")
    async def health() -> dict:
        return {
            "status": "Healthy",
            "model": {"name": card.model_name, "version": card.model_version, "adapter": card.adapter},
            "outboxPending": await outbox.pending(),
        }

    @app.get("/model/info")
    async def model_info() -> dict:
        return {
            "modelVersion": card.full_version,
            "adapter": card.adapter,
            "requiredFeatures": card.required_features,
            "featureMap": card.feature_map,
            "windowSize": card.window_size,
            "minWindow": card.min_window,
            "missingPolicy": card.missing_policy,
            "decision": {
                "warningIfAnomaly": card.decision.warning_if_anomaly,
                "criticalScoreAtOrAbove": card.decision.critical_score_at_or_above,
            },
            "notes": card.notes,
        }

    @app.post("/predict", response_model=AssessmentOut, dependencies=[Depends(require_key)])
    async def predict(m: MeasurementIn) -> AssessmentOut:
        """Dry run (nothing stored, nothing sent to the backend). Useful for testing a newly delivered model."""
        try:
            return await pipeline.predict_only(m)
        except UnitError as exc:
            raise unit_problem(exc) from exc

    @app.post("/ingest", response_model=IngestResult, status_code=202, dependencies=[Depends(require_key)])
    async def ingest(m: MeasurementIn, response: Response) -> IngestResult:
        """Same body as the backend's POST /api/measurements. 202 = accepted (delivery may be queued); 200 = duplicate."""
        try:
            result = await pipeline.ingest(m)
        except UnitError as exc:
            raise unit_problem(exc) from exc
        if result.duplicate:
            response.status_code = 200
        return result

    @app.post("/outbox/drain", dependencies=[Depends(require_key)])
    async def drain() -> dict:
        delivered, rejected = await pipeline.drain_outbox()
        return {"delivered": delivered, "rejected": rejected, "pending": await outbox.pending()}

    return app
