"""Adapter for a scikit-learn anomaly detector saved with joblib (e.g. IsolationForest) - one reading at a time.

model_card.json: adapter="sklearn", window_size=1, model_path="model.joblib", optional scaler_path / score_threshold.
Pin the SAME scikit-learn version used for training: a joblib/pickle file is not guaranteed to load across versions.
"""
from __future__ import annotations

import numpy as np

from ..card import ModelCard
from .base import ModelAdapter, ModelResult


class SklearnAdapter(ModelAdapter):
    def __init__(self, card: ModelCard) -> None:
        super().__init__(card)
        import joblib  # imported lazily so the baseline adapter works without scikit-learn

        self.model = joblib.load(card.model_dir / str(card.model_path))
        self.scaler = joblib.load(card.model_dir / card.scaler_path) if card.scaler_path else None

    def _frame(self, row: dict[str, float]):
        values = [[row[f] for f in self.card.required_features]]
        x = np.array(values, dtype=float)
        if self.scaler is not None:
            x = self.scaler.transform(x)
            return x
        if hasattr(self.model, "feature_names_in_"):
            import pandas as pd  # model was fitted on a DataFrame: keep column names to avoid warnings

            return pd.DataFrame(values, columns=list(self.card.required_features))
        return x

    def predict(self, window: list[dict[str, float]]) -> ModelResult:
        x = self._frame(window[-1])
        score: float | None = None
        if hasattr(self.model, "decision_function"):
            # scikit-learn convention: LOWER decision_function = MORE anomalous. We expose higher = more anomalous.
            score = round(-float(self.model.decision_function(x)[0]), 6)
        if self.card.score_threshold is not None and score is not None:
            is_anomaly = score >= self.card.score_threshold
        else:
            is_anomaly = int(self.model.predict(x)[0]) == -1
        return ModelResult(
            is_anomaly=bool(is_anomaly),
            score=score,
            evidence="model flagged this reading as unusual" if is_anomaly else None,
            details={"method": type(self.model).__name__},
        )
