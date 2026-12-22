"""Request/response models. The measurement body is IDENTICAL to the backend's POST /api/measurements."""
from __future__ import annotations

import math
import uuid
from datetime import datetime, timezone
from typing import Literal, Optional

from pydantic import BaseModel, Field, field_validator, model_validator


class ValueIn(BaseModel):
    type: str = Field(min_length=1, max_length=64)
    value: float
    unit: str = Field(min_length=1, max_length=16)

    @field_validator("value")
    @classmethod
    def _finite(cls, v: float) -> float:
        if not math.isfinite(v):
            raise ValueError("must be a finite number")
        return v


class MeasurementIn(BaseModel):
    eventId: uuid.UUID
    deviceSerial: str = Field(min_length=1, max_length=64)
    source: Literal["Device", "Simulator", "Manual"] = "Device"
    sequence: Optional[int] = None
    measuredAtUtc: datetime
    values: list[ValueIn] = Field(min_length=1)

    @field_validator("measuredAtUtc")
    @classmethod
    def _utc(cls, v: datetime) -> datetime:
        if v.tzinfo is None:
            raise ValueError("must include a timezone, e.g. 2026-12-04T09:15:03Z")
        return v.astimezone(timezone.utc)

    @model_validator(mode="after")
    def _no_duplicate_types(self) -> "MeasurementIn":
        types = [v.type for v in self.values]
        if len(types) != len(set(types)):
            raise ValueError("duplicate measurement type inside one batch")
        return self


RiskLevel = Literal["Normal", "Warning", "Critical"]


class AssessmentOut(BaseModel):
    """Matches `assessment` in the backend's POST /api/ai/assessments (docs/05)."""

    modelVersion: str
    riskLevel: RiskLevel
    riskScore: Optional[float] = None
    confidenceScore: Optional[float] = None
    explanation: Optional[str] = None
    assessedAtUtc: datetime
    # True = sensor/data-quality problem or model error: backend stores it but never opens an alert.
    qualityFlag: bool = False


class IngestResult(BaseModel):
    eventId: uuid.UUID
    duplicate: bool
    riskLevel: Optional[RiskLevel] = None
    delivery: Optional[Literal["delivered", "queued", "rejected"]] = None
