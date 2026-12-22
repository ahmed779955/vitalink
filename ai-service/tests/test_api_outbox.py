import asyncio
import json

from fastapi.testclient import TestClient

from app.backend_client import Outbox
from app.main import create_app

from .conftest import measurement


def _client(settings, backend, **s):
    return TestClient(create_app(settings(**s), transport=backend.transport))


def test_ingest_flow_payload_shape_and_insufficient_then_warning(settings, backend):
    with _client(settings, backend) as c:
        for i in range(15):                                   # warm-up: first readings are "insufficient data"
            r = c.post("/ingest", json=measurement(i))
            assert r.status_code == 202 and r.json()["delivery"] == "delivered" and r.json()["riskLevel"] == "Normal"
        first = backend.payloads[0]
        assert first["isReanalysis"] is False and first["eventId"] == first["measurement"]["eventId"]
        assert json.loads(first["assessment"]["explanation"])["reason"] == "insufficient_data"
        assert first["measurement"]["deviceSerial"] == "SIM-001" and first["assessment"]["modelVersion"] == "stat-baseline@0.1.0"
        assert set(first["assessment"]) == {"modelVersion", "riskLevel", "riskScore", "confidenceScore",
                                            "explanation", "assessedAtUtc", "qualityFlag"}
        assert set(backend.headers) == {"test-key"}           # API key is sent on every call

        spike = c.post("/ingest", json=measurement(15, hr=185.0))
        assert spike.json()["riskLevel"] == "Warning"          # anomaly -> Warning, never Critical by default
        sent = backend.payloads[-1]["assessment"]
        assert sent["riskLevel"] == "Warning" and "Heart Rate" in json.loads(sent["explanation"])["evidence"]


def test_duplicate_event_is_not_processed_or_forwarded_twice(settings, backend):
    with _client(settings, backend) as c:
        body = measurement(0)
        assert c.post("/ingest", json=body).status_code == 202
        again = c.post("/ingest", json=body)
        assert again.status_code == 200 and again.json()["duplicate"] is True
        assert len(backend.payloads) == 1


def test_backend_outage_queues_then_replays_same_event(settings, backend):
    backend.status = 503
    with _client(settings, backend) as c:
        r = c.post("/ingest", json=measurement(0))
        assert r.json()["delivery"] == "queued"
        assert c.get("/health").json()["outboxPending"] == 1
        backend.status = 201
        drained = c.post("/outbox/drain").json()
        assert drained == {"delivered": 1, "rejected": 0, "pending": 0}
        assert backend.payloads[0]["eventId"] == measurement(0)["eventId"]   # same id -> backend idempotency makes it safe


def test_auth_problem_is_retried_not_dropped(settings, backend):
    backend.status = 401
    with _client(settings, backend) as c:
        assert c.post("/ingest", json=measurement(0)).json()["delivery"] == "queued"


def test_backend_rejection_goes_to_dead_letter(settings, backend, tmp_path):
    backend.status = 422
    cfg = settings()
    with TestClient(create_app(cfg, transport=backend.transport)) as c:
        assert c.post("/ingest", json=measurement(0)).json()["delivery"] == "rejected"
        assert c.get("/health").json()["outboxPending"] == 0
    assert len(cfg.dead_letter_path.read_text().splitlines()) == 1


def test_intake_key_required_when_configured(settings, backend):
    with _client(settings, backend, intake_api_key="secret") as c:
        assert c.post("/ingest", json=measurement(0)).status_code == 401
        assert c.post("/ingest", json=measurement(0), headers={"X-Api-Key": "wrong"}).status_code == 401
        assert c.post("/ingest", json=measurement(0), headers={"X-Api-Key": "secret"}).status_code == 202
        assert c.get("/health").status_code == 200           # health stays open


def test_unsupported_unit_and_invalid_body(settings, backend):
    with _client(settings, backend) as c:
        bad = measurement(0)
        bad["values"][2] = {"type": "Temperature", "value": 300.0, "unit": "K"}
        r = c.post("/ingest", json=bad)
        assert r.status_code == 422 and r.json()["detail"]["errorCode"] == "UNIT_NOT_SUPPORTED"
        dup = measurement(1)
        dup["values"].append(dict(dup["values"][0]))
        assert c.post("/ingest", json=dup).status_code == 422
        naive_time = measurement(2)
        naive_time["measuredAtUtc"] = "2026-12-04T09:00:00"
        assert c.post("/ingest", json=naive_time).status_code == 422
    assert backend.payloads == []


def test_predict_is_a_dry_run(settings, backend):
    with _client(settings, backend) as c:
        for i in range(12):
            c.post("/ingest", json=measurement(i))
        sent = len(backend.payloads)
        r = c.post("/predict", json=measurement(12, hr=185.0))
        assert r.status_code == 200 and r.json()["riskLevel"] == "Warning"
        assert len(backend.payloads) == sent                              # nothing sent
        assert c.post("/ingest", json=measurement(12, hr=185.0)).status_code == 202   # same event still ingestible


def test_model_error_never_invents_risk(settings, backend, tmp_path):
    (tmp_path / "vitalink_model.py").write_text(
        "def load(d): return 1\ndef predict(m, w): raise RuntimeError('boom')\n", encoding="utf-8")
    from .conftest import write_card
    cfg = settings(model_card_path=write_card(tmp_path, "broken_card.json", adapter="python_module", module_path="vitalink_model.py",
                                              window_size=1, min_window=1))
    with TestClient(create_app(cfg, transport=backend.transport)) as c:
        assert c.post("/ingest", json=measurement(0)).json()["riskLevel"] == "Normal"
    sent = backend.payloads[0]["assessment"]
    assert sent["qualityFlag"] is True and json.loads(sent["explanation"])["reason"] == "data_quality_issue"


def test_outbox_drain_keeps_items_appended_during_drain(tmp_path):
    async def run():
        box = Outbox(tmp_path / "o.jsonl", tmp_path / "d.jsonl")
        await box.append({"eventId": "1"})
        await box.append({"eventId": "2"})

        async def send(payload):
            if payload["eventId"] == "1":
                await box.append({"eventId": "3"})   # a new failure arrives while draining
                return "delivered"
            return "retry"                            # backend down again: stop, keep order

        assert await box.drain(send) == (1, 0)
        remaining = [json.loads(x)["eventId"] for x in (tmp_path / "o.jsonl").read_text().splitlines()]
        assert remaining == ["2", "3"]
    asyncio.run(run())
