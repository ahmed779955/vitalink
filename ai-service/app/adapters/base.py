from __future__ import annotations

from abc import ABC, abstractmethod
from dataclasses import dataclass, field
from typing import Any

from ..card import ModelCard


@dataclass
class ModelResult:
    is_anomaly: bool = False
    score: float | None = None          # HIGHER = more anomalous (adapters must normalise to this direction)
    confidence: float | None = None     # only if the model really provides one; never invented
    quality_issue: bool = False         # sensor artifact / data-quality problem (not a patient problem)
    insufficient_data: bool = False
    evidence: str | None = None
    details: dict[str, Any] = field(default_factory=dict)


class ModelAdapter(ABC):
    def __init__(self, card: ModelCard) -> None:
        self.card = card

    @abstractmethod
    def predict(self, window: list[dict[str, float]]) -> ModelResult:
        """`window`: rows of {model feature name: value}, oldest -> newest; the last row is the current reading."""
