"""Adapter for ANY model (LSTM, autoencoder, ensemble...): your friend wraps it in one small Python file.

The file (module_path in model_card.json) must define two functions - see model/templates/vitalink_model_template.py:

    def load(model_dir: pathlib.Path) -> object            # load weights/scalers once at startup
    def predict(model: object, window: list[dict]) -> dict  # window rows: {feature name: value}, oldest -> newest

`predict` returns: {"is_anomaly": bool, "score": float|None, "confidence": float|None,
                    "quality_issue": bool (optional), "evidence": str|None (optional)}
`score` must be HIGHER = MORE anomalous. This file is executed locally: only use code your team trusts.
"""
from __future__ import annotations

import importlib.util
from typing import Any

from ..card import ModelCard
from .base import ModelAdapter, ModelResult


class PythonModuleAdapter(ModelAdapter):
    def __init__(self, card: ModelCard) -> None:
        super().__init__(card)
        path = (card.model_dir / str(card.module_path)).resolve()
        if not path.is_file():
            raise FileNotFoundError(f"module_path not found: {path}")
        spec = importlib.util.spec_from_file_location("vitalink_user_model", path)
        if spec is None or spec.loader is None:
            raise ImportError(f"cannot import {path}")
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        for name in ("load", "predict"):
            if not callable(getattr(module, name, None)):
                raise AttributeError(f"{path.name} must define a function '{name}'")
        self._module = module
        self._model = module.load(card.model_dir)

    def predict(self, window: list[dict[str, float]]) -> ModelResult:
        out: dict[str, Any] = self._module.predict(self._model, window)
        if not isinstance(out, dict) or "is_anomaly" not in out:
            raise ValueError("predict() must return a dict containing 'is_anomaly'")
        score = out.get("score")
        confidence = out.get("confidence")
        return ModelResult(
            is_anomaly=bool(out["is_anomaly"]),
            score=None if score is None else float(score),
            confidence=None if confidence is None else float(confidence),
            quality_issue=bool(out.get("quality_issue", False)),
            evidence=out.get("evidence"),
            details={"method": "python_module"},
        )
