"""HTTP client for the VitalLink backend (POST /api/ai/assessments) + a durable outbox for outages.

Reliability rules (the proposal stresses data loss under unstable networks):
  * network error / 5xx / 429 / 401 / 403  -> "retry": retried with backoff, then kept in the outbox (never dropped)
  * 200 / 201                              -> "delivered" (200 = backend already had it: idempotent)
  * other 4xx (400/404/409/422)            -> "rejected": moved to the dead-letter file for a human to inspect
The SAME eventId is always re-sent, so the backend's idempotency makes retries safe.
Logs never contain measurement values or patient data.
"""
from __future__ import annotations

import asyncio
import json
import logging
from pathlib import Path
from typing import Any, Awaitable, Callable, Literal

import httpx

log = logging.getLogger("vitalink.ai.backend")
Delivery = Literal["delivered", "retry", "rejected"]
_RETRY_STATUS = {401, 403, 408, 429}


class BackendClient:
    def __init__(
        self,
        base_url: str,
        api_key: str,
        *,
        verify_tls: bool = True,
        timeout: float = 10.0,
        max_attempts: int = 3,
        backoff_base: float = 0.5,
        transport: httpx.AsyncBaseTransport | None = None,
        sleep: Callable[[float], Awaitable[None]] = asyncio.sleep,
    ) -> None:
        self._client = httpx.AsyncClient(
            base_url=base_url,
            timeout=timeout,
            verify=verify_tls,
            transport=transport,
            headers={"X-Api-Key": api_key},
        )
        self._max_attempts = max_attempts
        self._backoff_base = backoff_base
        self._sleep = sleep

    async def send(self, payload: dict[str, Any]) -> Delivery:
        event_id = payload.get("eventId")
        for attempt in range(1, self._max_attempts + 1):
            try:
                response = await self._client.post("/api/ai/assessments", json=payload)
            except httpx.HTTPError as exc:
                log.warning("backend unreachable (event %s, attempt %d): %s", event_id, attempt, type(exc).__name__)
            else:
                status = response.status_code
                if status in (200, 201):
                    return "delivered"
                if status >= 500 or status in _RETRY_STATUS:
                    log.warning("backend returned %d (event %s, attempt %d)", status, event_id, attempt)
                else:
                    log.error("backend rejected event %s with %d", event_id, status)
                    return "rejected"
            if attempt < self._max_attempts:
                await self._sleep(self._backoff_base * (2 ** (attempt - 1)))
        return "retry"

    async def aclose(self) -> None:
        await self._client.aclose()


class Outbox:
    """Append-only JSONL file of payloads that could not be delivered yet (survives restarts)."""

    def __init__(self, path: Path, dead_letter_path: Path) -> None:
        self._path = Path(path)
        self._dead = Path(dead_letter_path)
        self._lock = asyncio.Lock()          # protects file reads/writes (held only briefly)
        self._drain_lock = asyncio.Lock()    # only one drain at a time (held during network IO)
        self._path.parent.mkdir(parents=True, exist_ok=True)
        self._dead.parent.mkdir(parents=True, exist_ok=True)

    def _read(self) -> list[dict[str, Any]]:
        if not self._path.exists():
            return []
        with self._path.open("r", encoding="utf-8") as fh:
            return [json.loads(line) for line in fh if line.strip()]

    def _write(self, items: list[dict[str, Any]]) -> None:
        tmp = self._path.with_suffix(".tmp")
        with tmp.open("w", encoding="utf-8") as fh:
            for item in items:
                fh.write(json.dumps(item, ensure_ascii=False) + "\n")
        tmp.replace(self._path)

    async def append(self, payload: dict[str, Any]) -> None:
        async with self._lock:
            with self._path.open("a", encoding="utf-8") as fh:
                fh.write(json.dumps(payload, ensure_ascii=False) + "\n")

    async def dead_letter(self, payload: dict[str, Any]) -> None:
        async with self._lock:
            with self._dead.open("a", encoding="utf-8") as fh:
                fh.write(json.dumps(payload, ensure_ascii=False) + "\n")

    async def pending(self) -> int:
        async with self._lock:
            return len(self._read())

    async def drain(self, send: Callable[[dict[str, Any]], Awaitable[Delivery]]) -> tuple[int, int]:
        """Try to deliver queued payloads in order. Stops at the first 'retry' (backend still down)."""
        async with self._drain_lock:
            async with self._lock:
                items = self._read()
            delivered = rejected = processed = 0
            for payload in items:
                outcome = await send(payload)
                if outcome == "retry":
                    break
                processed += 1
                if outcome == "delivered":
                    delivered += 1
                else:
                    rejected += 1
                    await self.dead_letter(payload)
            if processed:
                async with self._lock:
                    # New failures are only appended at the end, so the processed items are a prefix.
                    self._write(self._read()[processed:])
            return delivered, rejected
