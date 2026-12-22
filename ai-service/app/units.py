"""Unit normalisation. Mirrors the backend rules (docs/03): canonical units + F->C and mmol/L->mg/dL."""
from __future__ import annotations

from .schemas import ValueIn

CANONICAL_UNITS: dict[str, str] = {
    "HeartRate": "bpm",
    "RespiratoryRate": "breaths/min",
    "Temperature": "C",
    "SpO2": "%",
    "SystolicBloodPressure": "mmHg",
    "DiastolicBloodPressure": "mmHg",
    "MeanArterialPressure": "mmHg",
    "PulseRate": "bpm",
    "BloodGlucose": "mg/dL",
}

_ALIASES = {"°c": "c", "celsius": "c", "brpm": "breaths/min", "/min": "breaths/min"}


class UnitError(ValueError):
    pass


def _clean(unit: str) -> str:
    u = unit.strip().lower()
    return _ALIASES.get(u, u)


def normalize(values: list[ValueIn]) -> dict[str, float]:
    """Return {measurement type code: value in canonical unit}. Unknown type codes are ignored here
    (the backend validates them); a known type with an unsupported unit raises UnitError."""
    out: dict[str, float] = {}
    for item in values:
        canonical = CANONICAL_UNITS.get(item.type)
        if canonical is None:
            continue
        unit = _clean(item.unit)
        if unit == _clean(canonical):
            out[item.type] = item.value
        elif item.type == "Temperature" and unit in {"f", "°f", "fahrenheit"}:
            out[item.type] = (item.value - 32.0) * 5.0 / 9.0
        elif item.type == "BloodGlucose" and unit == "mmol/l":
            out[item.type] = item.value * 18.016
        else:
            raise UnitError(f"unit '{item.unit}' is not supported for {item.type} (expected {canonical})")
    return out
