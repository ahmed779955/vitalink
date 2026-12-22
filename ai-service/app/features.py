"""Turn buffered readings into the model's input window (list of {feature name: value}, oldest -> newest)."""
from __future__ import annotations

from datetime import datetime

from .buffer import BufferEntry
from .card import ModelCard


def build_window(entries: list[BufferEntry], card: ModelCard) -> list[dict[str, float]] | None:
    """Return up to `card.window_size` complete rows, or None when the model cannot be run yet.

    The LAST entry is the reading being assessed: if it lacks a required feature (and `missing_policy`
    cannot fill it) we return None (-> "insufficient data", never a guess). Earlier incomplete rows are skipped.
    """
    if not entries:
        return None
    code_for = {model_name: code for code, model_name in card.feature_map.items()}
    last_known: dict[str, tuple[datetime, float]] = {}
    rows: list[dict[str, float]] = []

    for idx, entry in enumerate(entries):
        for feat in card.required_features:
            code = code_for[feat]
            if code in entry.values:
                last_known[feat] = (entry.t, entry.values[code])
        row: dict[str, float] = {}
        complete = True
        for feat in card.required_features:
            code = code_for[feat]
            if code in entry.values:
                row[feat] = entry.values[code]
            elif (
                card.missing_policy == "ffill"
                and feat in last_known
                and (entry.t - last_known[feat][0]).total_seconds() <= card.max_age_seconds
            ):
                row[feat] = last_known[feat][1]
            else:
                complete = False
                break
        if complete:
            rows.append(row)
        elif idx == len(entries) - 1:
            return None

    rows = rows[-card.window_size:]
    if len(rows) < card.min_window:
        return None
    return rows
