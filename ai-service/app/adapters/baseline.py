"""Statistical placeholder (rolling z-score). NOT a trained model and NOT the team's AI.

It exists only so the whole pipeline (AI service -> backend -> alerts -> UI) can be demonstrated and tested
before the real model arrives. Its ModelVersion is `stat-baseline@...`, so it is never confused with the real one.
"""
from __future__ import annotations

import numpy as np

from .base import ModelAdapter, ModelResult


class BaselineAdapter(ModelAdapter):
    def predict(self, window: list[dict[str, float]]) -> ModelResult:
        z_threshold = float(self.card.params.get("z_threshold", 5.0))
        history, current = window[:-1], window[-1]
        if len(history) < 2:
            return ModelResult(insufficient_data=True)

        flagged: list[str] = []
        top_z = 0.0
        for feat in self.card.required_features:
            series = np.array([row[feat] for row in history], dtype=float)
            mean = float(series.mean())
            # Floor on the spread: a perfectly flat history must not make tiny changes look huge.
            spread = max(float(series.std()), 0.02 * abs(mean), 1e-3)
            z = (current[feat] - mean) / spread
            top_z = max(top_z, abs(z))
            if abs(z) >= z_threshold:
                flagged.append(f"{feat}: value {current[feat]:.1f} vs recent mean {mean:.1f} (z={z:.1f})")

        return ModelResult(
            is_anomaly=bool(flagged),
            score=round(top_z, 3),
            evidence="; ".join(flagged) if flagged else None,
            details={"method": "rolling_zscore", "z_threshold": z_threshold},
        )
