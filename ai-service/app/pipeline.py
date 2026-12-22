"""The whole flow for one reading: normalise -> buffer -> window -> model -> decision -> backend (or outbox)."""
from __future__ import annotations

import asyncio
import logging
from datetime import datetime, timezone
from typing import Callable

from .adapters.base import ModelAdapter, ModelResult
from .backend_client import BackendClient, Outbox
from .buffer import BufferEntry, ReadingBuffer
from .card import ModelCard
from .decision import build_assessment
from .features import build_window
from .schemas import AssessmentOut, IngestResult, MeasurementIn
from .units import normalize

log = logging.getLogger("vitalink.ai.pipeline")


def _utcnow() -> datetime:
    return datetime.now(timezone.utc)


class Pipeline:
    def __init__(
        self,
        card: ModelCard,
        adapter: ModelAdapter,
        buffer: ReadingBuffer,
        client: BackendClient,
        outbox: Outbox,
        now: Callable[[], datetime] = _utcnow,
    ) -> None:
        self.card, self.adapter, self.buffer, self.client, self.outbox, self._now = card, adapter, buffer, client, outbox, now
        self._lock = asyncio.Lock()  # keeps per-device ordering simple: one reading at a time

    async def _assess(self, entries: list[BufferEntry]) -> AssessmentOut:
        window = build_window(entries, self.card)
        if window is None:
            result = ModelResult(insufficient_data=True)
        else:
            try:
                result = await asyncio.to_thread(self.adapter.predict, window)
            except Exception as exc:  # a broken model must never crash ingestion or invent a risk level
                log.error("model error: %s", type(exc).__name__)
                result = ModelResult(quality_issue=True, evidence="model_error", details={"method": "error"})
        return build_assessment(self.card, result, self._now())

    @staticmethod
    def _entry(m: MeasurementIn) -> BufferEntry:
        return BufferEntry(t=m.measuredAtUtc, values=normalize(m.values), event_id=str(m.eventId))

    async def predict_only(self, m: MeasurementIn) -> AssessmentOut:
        """Dry run: assess using the stored history + this reading, WITHOUT storing it or calling the backend."""
        async with self._lock:
            entries = self.buffer.with_candidate(m.deviceSerial, self._entry(m))
            return await self._assess(entries)

    async def ingest(self, m: MeasurementIn) -> IngestResult:
        async with self._lock:
            entry = self._entry(m)
            if not self.buffer.add(m.deviceSerial, entry):
                return IngestResult(eventId=m.eventId, duplicate=True)
            assessment = await self._assess(self.buffer.entries(m.deviceSerial))

        payload = {
            "eventId": str(m.eventId),
            "isReanalysis": False,
            "measurement": m.model_dump(mode="json"),   # original payload; the backend does its own validation/conversion
            "assessment": assessment.model_dump(mode="json"),
        }
        outcome = await self.client.send(payload)
        if outcome == "delivered":
            delivery = "delivered"
        elif outcome == "rejected":
            await self.outbox.dead_letter(payload)
            delivery = "rejected"
        else:
            await self.outbox.append(payload)
            delivery = "queued"
        return IngestResult(eventId=m.eventId, duplicate=False, riskLevel=assessment.riskLevel, delivery=delivery)

    async def drain_outbox(self) -> tuple[int, int]:
        return await self.outbox.drain(self.client.send)
