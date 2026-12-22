"""model_card.json: the single file that describes HOW the delivered model must be fed and read.

Your friend fills this in (see MODEL_HANDOFF_CHECKLIST.md). Nothing about the model is hardcoded elsewhere.
"""
from __future__ import annotations

import json
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

# VitalLink measurement type code -> feature name used by the notebook's datasets (edit per model).
DEFAULT_FEATURE_MAP: dict[str, str] = {
    "HeartRate": "Heart Rate",
    "RespiratoryRate": "Respiratory Rate",
    "Temperature": "Body Temperature",
    "SpO2": "Oxygen Saturation",
    "SystolicBloodPressure": "Systolic Blood Pressure",
    "DiastolicBloodPressure": "Diastolic Blood Pressure",
    "MeanArterialPressure": "Mean Arterial Pressure",
}

ADAPTERS = {"baseline", "sklearn", "python_module"}
MISSING_POLICIES = {"skip", "ffill"}


@dataclass
class DecisionPolicy:
    # An unsupervised anomaly is "unusual", not "dangerous": by default it maps to Warning only.
    warning_if_anomaly: bool = True
    # Critical is produced ONLY if this score threshold is set explicitly (and reviewed by the supervisor).
    critical_score_at_or_above: float | None = None


@dataclass
class ModelCard:
    model_name: str
    model_version: str
    adapter: str = "baseline"
    model_dir: Path = Path(".")
    model_path: str | None = None
    scaler_path: str | None = None
    module_path: str | None = None
    window_size: int = 1
    min_window: int = 1
    required_features: list[str] = field(default_factory=list)
    feature_map: dict[str, str] = field(default_factory=lambda: dict(DEFAULT_FEATURE_MAP))
    missing_policy: str = "skip"
    max_age_seconds: float = 300.0
    score_threshold: float | None = None
    decision: DecisionPolicy = field(default_factory=DecisionPolicy)
    params: dict[str, Any] = field(default_factory=dict)
    sample_values: dict[str, float] = field(default_factory=dict)
    notes: str = ""

    @classmethod
    def from_dict(cls, raw: dict[str, Any], model_dir: Path) -> "ModelCard":
        d = dict(raw)
        decision = DecisionPolicy(**d.pop("decision", {}))
        card = cls(
            model_name=d.pop("model_name"),
            model_version=str(d.pop("model_version")),
            model_dir=model_dir,
            decision=decision,
            **{k: v for k, v in d.items() if k in cls.__dataclass_fields__ and k != "model_dir"},
        )
        card.validate()
        return card

    @classmethod
    def load(cls, path: str | Path) -> "ModelCard":
        path = Path(path)
        raw = json.loads(path.read_text(encoding="utf-8"))
        return cls.from_dict(raw, path.parent)

    def validate(self) -> None:
        problems: list[str] = []
        if self.adapter not in ADAPTERS:
            problems.append(f"adapter must be one of {sorted(ADAPTERS)}")
        if self.missing_policy not in MISSING_POLICIES:
            problems.append(f"missing_policy must be one of {sorted(MISSING_POLICIES)}")
        if self.window_size < 1:
            problems.append("window_size must be >= 1")
        if not 1 <= self.min_window <= max(self.window_size, 1):
            problems.append("min_window must be between 1 and window_size")
        if not self.required_features:
            problems.append("required_features must list the model's input features in model order")
        mapped = set(self.feature_map.values())
        for feat in self.required_features:
            if feat not in mapped:
                problems.append(f"required feature '{feat}' has no VitalLink type in feature_map")
        if self.adapter == "sklearn" and not self.model_path:
            problems.append("adapter 'sklearn' needs model_path")
        if self.adapter == "sklearn" and self.window_size != 1:
            problems.append("adapter 'sklearn' supports window_size 1 only (use 'python_module' for sequence models)")
        if self.adapter == "python_module" and not self.module_path:
            problems.append("adapter 'python_module' needs module_path")
        if problems:
            raise ValueError("Invalid model_card.json: " + "; ".join(problems))

    @property
    def full_version(self) -> str:
        return f"{self.model_name}@{self.model_version}"
