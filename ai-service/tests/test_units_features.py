from datetime import timedelta

import pytest

from app.buffer import BufferEntry, ReadingBuffer
from app.card import ModelCard
from app.features import build_window
from app.schemas import ValueIn
from app.units import UnitError, normalize

from .conftest import FEATURES, T0, card_dict


def _card(tmp_path, **o) -> ModelCard:
    return ModelCard.from_dict(card_dict(**o), tmp_path)


def _full(t, **over):
    v = {"HeartRate": 75.0, "RespiratoryRate": 16.0, "Temperature": 36.8, "SpO2": 97.0,
         "SystolicBloodPressure": 120.0, "DiastolicBloodPressure": 80.0}
    v.update(over)
    return BufferEntry(t=t, values=v, event_id=str(t))


def test_unit_conversion_and_unknown_types():
    out = normalize([
        ValueIn(type="Temperature", value=98.6, unit="F"),
        ValueIn(type="BloodGlucose", value=5.0, unit="mmol/L"),
        ValueIn(type="HeartRate", value=80, unit="bpm"),
        ValueIn(type="SomethingNew", value=1, unit="x"),
    ])
    assert out["Temperature"] == pytest.approx(37.0, abs=0.01)
    assert out["BloodGlucose"] == pytest.approx(90.08, abs=0.01)
    assert out["HeartRate"] == 80
    assert "SomethingNew" not in out


def test_unsupported_unit_raises():
    with pytest.raises(UnitError):
        normalize([ValueIn(type="Temperature", value=300, unit="K")])


def test_window_needs_min_rows(tmp_path):
    card = _card(tmp_path, min_window=5, window_size=8)
    entries = [_full(T0 + timedelta(minutes=i)) for i in range(4)]
    assert build_window(entries, card) is None
    entries.append(_full(T0 + timedelta(minutes=4)))
    window = build_window(entries, card)
    assert window is not None and len(window) == 5
    assert list(window[0].keys()) == FEATURES


def test_window_is_capped_at_window_size(tmp_path):
    card = _card(tmp_path, min_window=3, window_size=4)
    window = build_window([_full(T0 + timedelta(minutes=i)) for i in range(20)], card)
    assert len(window) == 4


def test_missing_policy_skip_returns_none_when_current_incomplete(tmp_path):
    card = _card(tmp_path, missing_policy="skip", min_window=1, window_size=3)
    cur = _full(T0 + timedelta(minutes=2))
    del cur.values["SpO2"]
    assert build_window([_full(T0), _full(T0 + timedelta(minutes=1)), cur], card) is None


def test_missing_policy_ffill_uses_recent_value_only(tmp_path):
    card = _card(tmp_path, missing_policy="ffill", max_age_seconds=120, min_window=1, window_size=3)
    fresh = _full(T0 + timedelta(minutes=1))
    del fresh.values["SpO2"]
    window = build_window([_full(T0), fresh], card)
    assert window is not None and window[-1]["Oxygen Saturation"] == 97.0

    stale = _full(T0 + timedelta(minutes=10))
    del stale.values["SpO2"]
    assert build_window([_full(T0), stale], card) is None   # last SpO2 is 10 min old > 120 s


def test_buffer_dedup_and_late_data_order():
    buf = ReadingBuffer()
    a, b = _full(T0 + timedelta(minutes=2)), _full(T0)
    assert buf.add("d", a) is True
    assert buf.add("d", a) is False            # same eventId
    assert buf.add("d", b) is True             # arrives late but is placed first
    assert [e.t for e in buf.entries("d")] == [b.t, a.t]
