import json
import textwrap
from datetime import datetime, timezone

import joblib
import numpy as np
import pandas as pd
import pytest
from sklearn.ensemble import IsolationForest

from app.adapters import create_adapter
from app.adapters.base import ModelResult
from app.card import ModelCard
from app.decision import build_assessment

from .conftest import FEATURES, card_dict

NOW = datetime(2026, 12, 4, 9, 0, tzinfo=timezone.utc)
BASE = {"Heart Rate": 75.0, "Respiratory Rate": 16.0, "Body Temperature": 36.8,
        "Oxygen Saturation": 97.0, "Systolic Blood Pressure": 120.0, "Diastolic Blood Pressure": 80.0}


def _rows(n=12, last=None):
    rows = [{f: v * (1 + 0.004 * ((i % 5) - 2)) for f, v in BASE.items()} for i in range(n)]
    if last:
        rows[-1] = last
    return rows


def test_baseline_flags_spike_not_normal(tmp_path):
    card = ModelCard.from_dict(card_dict(), tmp_path)
    adapter = create_adapter(card)
    normal = adapter.predict(_rows())
    assert normal.is_anomaly is False and normal.score is not None
    spike = adapter.predict(_rows(last={**BASE, "Heart Rate": 190.0}))
    assert spike.is_anomaly is True and "Heart Rate" in spike.evidence
    assert spike.score > normal.score


@pytest.mark.parametrize("as_frame", [False, True])
def test_sklearn_adapter_numpy_and_dataframe_fit(tmp_path, as_frame):
    rng = np.random.default_rng(0)
    X = np.array([[v for v in BASE.values()]]) * (1 + rng.normal(0, 0.02, size=(500, 6)))
    data = pd.DataFrame(X, columns=FEATURES) if as_frame else X
    joblib.dump(IsolationForest(contamination=0.01, random_state=0).fit(data), tmp_path / "model.joblib")
    card = ModelCard.from_dict(card_dict(adapter="sklearn", model_path="model.joblib", window_size=1, min_window=1), tmp_path)
    adapter = create_adapter(card)
    normal = adapter.predict([dict(BASE)])
    extreme = adapter.predict([{f: v * 2.5 for f, v in BASE.items()}])
    assert extreme.is_anomaly is True
    assert extreme.score > normal.score          # higher = more anomalous


def test_sklearn_score_threshold_overrides_predict(tmp_path):
    rng = np.random.default_rng(1)
    X = np.array([[v for v in BASE.values()]]) * (1 + rng.normal(0, 0.02, size=(300, 6)))
    joblib.dump(IsolationForest(random_state=0).fit(X), tmp_path / "m.joblib")
    card = ModelCard.from_dict(
        card_dict(adapter="sklearn", model_path="m.joblib", window_size=1, min_window=1, score_threshold=99.0), tmp_path)
    assert create_adapter(card).predict([{f: v * 2.5 for f, v in BASE.items()}]).is_anomaly is False


def test_python_module_adapter(tmp_path):
    (tmp_path / "vitalink_model.py").write_text(textwrap.dedent("""
        def load(model_dir):
            return {"limit": 100.0}
        def predict(model, window):
            hr = window[-1]["Heart Rate"]
            return {"is_anomaly": hr > model["limit"], "score": hr, "confidence": None, "evidence": "hr high"}
    """), encoding="utf-8")
    card = ModelCard.from_dict(card_dict(adapter="python_module", module_path="vitalink_model.py", window_size=1, min_window=1), tmp_path)
    adapter = create_adapter(card)
    assert adapter.predict([{**BASE, "Heart Rate": 150.0}]).is_anomaly is True
    assert adapter.predict([dict(BASE)]).is_anomaly is False


def test_python_module_missing_functions(tmp_path):
    (tmp_path / "vitalink_model.py").write_text("def load(d): return 1\n", encoding="utf-8")
    card = ModelCard.from_dict(card_dict(adapter="python_module", module_path="vitalink_model.py", window_size=1, min_window=1), tmp_path)
    with pytest.raises(AttributeError):
        create_adapter(card)


@pytest.mark.parametrize("override, fragment", [
    ({"adapter": "magic"}, "adapter must be one of"),
    ({"min_window": 99}, "min_window"),
    ({"required_features": ["Heart Rate", "Not Mapped"]}, "no VitalLink type"),
    ({"adapter": "sklearn", "model_path": "m.joblib", "window_size": 5, "min_window": 1}, "window_size 1 only"),
    ({"adapter": "python_module"}, "needs module_path"),
])
def test_card_validation(tmp_path, override, fragment):
    with pytest.raises(ValueError, match=fragment):
        ModelCard.from_dict(card_dict(**override), tmp_path)


def _card(tmp_path, **o):
    return ModelCard.from_dict(card_dict(**o), tmp_path)


def test_anomaly_is_warning_by_default_never_critical(tmp_path):
    out = build_assessment(_card(tmp_path), ModelResult(is_anomaly=True, score=999.0, evidence="x"), NOW)
    assert out.riskLevel == "Warning" and out.qualityFlag is False
    assert out.modelVersion == "stat-baseline@0.1.0"
    assert json.loads(out.explanation)["evidence"] == "x"


def test_critical_only_when_threshold_configured(tmp_path):
    card = _card(tmp_path, decision={"warning_if_anomaly": True, "critical_score_at_or_above": 10.0})
    assert build_assessment(card, ModelResult(is_anomaly=True, score=12.0), NOW).riskLevel == "Critical"
    assert build_assessment(card, ModelResult(is_anomaly=True, score=5.0), NOW).riskLevel == "Warning"


def test_normal_insufficient_and_quality(tmp_path):
    card = _card(tmp_path)
    assert build_assessment(card, ModelResult(is_anomaly=False, score=1.0), NOW).riskLevel == "Normal"
    insufficient = build_assessment(card, ModelResult(insufficient_data=True), NOW)
    assert insufficient.riskLevel == "Normal" and json.loads(insufficient.explanation)["reason"] == "insufficient_data"
    quality = build_assessment(card, ModelResult(is_anomaly=True, quality_issue=True), NOW)
    assert quality.riskLevel == "Normal" and quality.qualityFlag is True
