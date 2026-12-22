from __future__ import annotations

import json
import uuid
from datetime import datetime, timedelta, timezone

import httpx
import pytest

from app.config import Settings

T0 = datetime(2026, 12, 4, 9, 0, 0, tzinfo=timezone.utc)
FEATURES = [
    "Heart Rate", "Respiratory Rate", "Body Temperature",
    "Oxygen Saturation", "Systolic Blood Pressure", "Diastolic Blood Pressure",
]


def card_dict(**overrides) -> dict:
    card = {
        "model_name": "stat-baseline",
        "model_version": "0.1.0",
        "adapter": "baseline",
        "window_size": 30,
        "min_window": 10,
        "required_features": FEATURES,
        "feature_map": {
            "HeartRate": "Heart Rate", "RespiratoryRate": "Respiratory Rate", "Temperature": "Body Temperature",
            "SpO2": "Oxygen Saturation", "SystolicBloodPressure": "Systolic Blood Pressure",
            "DiastolicBloodPressure": "Diastolic Blood Pressure",
        },
        "missing_policy": "ffill",
        "max_age_seconds": 300,
        "params": {"z_threshold": 5.0},
        "decision": {"warning_if_anomaly": True, "critical_score_at_or_above": None},
    }
    card.update(overrides)
    return card


def write_card(tmp_path, name="model_card.json", **overrides):
    path = tmp_path / name
    path.write_text(json.dumps(card_dict(**overrides)), encoding="utf-8")
    return path


def measurement(i: int, *, hr=75.0, device="SIM-001", event_id=None, extra=None, drop=()) -> dict:
    """A body identical to the backend's POST /api/measurements. Small deterministic wobble on every reading."""
    wobble = (i % 5) - 2
    values = {
        "HeartRate": (hr + wobble, "bpm"),
        "RespiratoryRate": (16 + (wobble % 2), "breaths/min"),
        "Temperature": (36.8 + 0.05 * wobble, "C"),
        "SpO2": (97 + (wobble % 2), "%"),
        "SystolicBloodPressure": (120 + wobble, "mmHg"),
        "DiastolicBloodPressure": (80 + wobble, "mmHg"),
    }
    for t in drop:
        values.pop(t)
    if extra:
        values.update(extra)
    return {
        "eventId": str(event_id or uuid.UUID(int=i + 1)),
        "deviceSerial": device,
        "source": "Simulator",
        "sequence": i,
        "measuredAtUtc": (T0 + timedelta(seconds=60 * i)).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "values": [{"type": k, "value": v, "unit": u} for k, (v, u) in values.items()],
    }


class FakeBackend:
    """Stands in for the VitalLink API. Records what the AI service sends."""

    def __init__(self) -> None:
        self.status = 201
        self.payloads: list[dict] = []
        self.headers: list[str | None] = []

    def handler(self, request: httpx.Request) -> httpx.Response:
        assert request.url.path == "/api/ai/assessments"
        self.headers.append(request.headers.get("x-api-key"))
        if self.status in (200, 201):
            self.payloads.append(json.loads(request.content))
        return httpx.Response(self.status, json={})

    @property
    def transport(self) -> httpx.MockTransport:
        return httpx.MockTransport(self.handler)


@pytest.fixture
def backend() -> FakeBackend:
    return FakeBackend()


@pytest.fixture
def settings(tmp_path):
    def make(**overrides) -> Settings:
        params = dict(
            model_card_path=write_card(tmp_path),
            backend_base_url="http://backend.test",
            backend_api_key="test-key",
            backend_verify_tls=True,
            intake_api_key="",
            outbox_path=tmp_path / "data" / "outbox.jsonl",
            dead_letter_path=tmp_path / "data" / "dead.jsonl",
            outbox_replay_seconds=None,
            backend_backoff_seconds=0.0,
        )
        params.update(overrides)
        return Settings(**params)
    return make
