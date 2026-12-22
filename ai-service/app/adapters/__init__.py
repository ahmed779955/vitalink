from __future__ import annotations

from ..card import ModelCard
from .base import ModelAdapter, ModelResult

__all__ = ["ModelAdapter", "ModelResult", "create_adapter"]


def create_adapter(card: ModelCard) -> ModelAdapter:
    if card.adapter == "baseline":
        from .baseline import BaselineAdapter

        return BaselineAdapter(card)
    if card.adapter == "sklearn":
        from .sklearn_iforest import SklearnAdapter

        return SklearnAdapter(card)
    if card.adapter == "python_module":
        from .python_module import PythonModuleAdapter

        return PythonModuleAdapter(card)
    raise ValueError(f"unknown adapter '{card.adapter}'")
