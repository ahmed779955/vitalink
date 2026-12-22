"""Smoke-test a delivered model BEFORE wiring it in:   python -m app.validate model/model_card.json

Checks: the card is valid, the adapter loads, predict() runs on a synthetic normal window and returns the
expected shape, scores are finite, and (as a WARNING only) an extreme outlier is flagged. It proves the model
can be loaded and called; it says NOTHING about clinical accuracy.
"""
from __future__ import annotations

import math
import sys
from pathlib import Path

from .adapters import create_adapter
from .card import ModelCard

DEFAULT_SAMPLES = {
    "Heart Rate": 75.0, "Respiratory Rate": 16.0, "Body Temperature": 36.8, "Oxygen Saturation": 97.0,
    "Systolic Blood Pressure": 120.0, "Diastolic Blood Pressure": 80.0, "Mean Arterial Pressure": 93.0,
}


def _window(card: ModelCard, outlier: bool) -> list[dict[str, float]]:
    base = {}
    for feat in card.required_features:
        value = card.sample_values.get(feat, DEFAULT_SAMPLES.get(feat))
        if value is None:
            raise ValueError(f"no sample value for feature '{feat}': add it to sample_values in model_card.json")
        base[feat] = float(value)
    n = max(card.window_size, card.min_window, 12)
    rows = [{f: v * (1 + 0.004 * ((i % 5) - 2)) for f, v in base.items()} for i in range(n)]
    if outlier:
        rows[-1] = {f: v * 2.5 for f, v in base.items()}
    return rows[-card.window_size:] if card.window_size > 1 else rows[-1:]


def main(argv: list[str]) -> int:
    path = Path(argv[1]) if len(argv) > 1 else Path("model/model_card.json")
    failures = 0

    def ok(msg: str) -> None:
        print(f"[PASS] {msg}")

    def fail(msg: str) -> None:
        nonlocal failures
        failures += 1
        print(f"[FAIL] {msg}")

    try:
        card = ModelCard.load(path)
        ok(f"model_card.json is valid ({card.full_version}, adapter={card.adapter})")
    except Exception as exc:
        fail(f"model_card.json: {exc}")
        return 1
    try:
        adapter = create_adapter(card)
        ok("adapter/model loaded")
    except Exception as exc:
        fail(f"loading the model failed: {type(exc).__name__}: {exc}")
        return 1
    try:
        normal = adapter.predict(_window(card, outlier=False))
        ok(f"predict() on a normal window -> anomaly={normal.is_anomaly}, score={normal.score}")
        if normal.score is not None and not math.isfinite(normal.score):
            fail("score is not finite")
        if normal.is_anomaly:
            print("[WARN] a typical normal window was flagged as anomalous: check threshold/feature order/units")
        extreme = adapter.predict(_window(card, outlier=True))
        ok(f"predict() on an extreme outlier -> anomaly={extreme.is_anomaly}, score={extreme.score}")
        if not extreme.is_anomaly:
            print("[WARN] an extreme outlier (2.5x every value) was NOT flagged: check score direction/threshold")
        if (normal.score is not None and extreme.score is not None and extreme.score <= normal.score):
            print("[WARN] outlier score <= normal score: the score must be HIGHER for MORE anomalous readings")
    except Exception as exc:
        fail(f"predict() failed: {type(exc).__name__}: {exc}")
    print("RESULT:", "OK" if failures == 0 else f"{failures} problem(s)")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
