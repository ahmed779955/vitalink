"""Model output -> the assessment the backend expects (riskLevel Normal/Warning/Critical).

Safety stance (documented in docs/09): an unsupervised anomaly means "unusual pattern, please review", not
"dangerous". So by default an anomaly becomes at most WARNING. CRITICAL is produced only when the model card
explicitly sets `decision.critical_score_at_or_above` (a decision the supervisor must review).
"""
from __future__ import annotations

import json
from datetime import datetime

from .adapters.base import ModelResult
from .card import ModelCard
from .schemas import AssessmentOut


def build_assessment(card: ModelCard, result: ModelResult, now: datetime) -> AssessmentOut:
    explanation: dict = {"method": result.details.get("method"), "model": card.full_version}

    if result.insufficient_data:
        explanation["reason"] = "insufficient_data"
        return _out(card, "Normal", None, None, explanation, now, quality=False)

    if result.quality_issue:
        explanation["reason"] = "data_quality_issue"
        if result.evidence:
            explanation["evidence"] = result.evidence
        return _out(card, "Normal", result.score, result.confidence, explanation, now, quality=True)

    level = "Normal"
    if result.is_anomaly and card.decision.warning_if_anomaly:
        level = "Warning"
    crit = card.decision.critical_score_at_or_above
    if result.is_anomaly and crit is not None and result.score is not None and result.score >= crit:
        level = "Critical"

    if result.evidence:
        explanation["evidence"] = result.evidence
    explanation["anomaly"] = bool(result.is_anomaly)
    return _out(card, level, result.score, result.confidence, explanation, now, quality=False)


def _out(card, level, score, confidence, explanation, now, quality) -> AssessmentOut:
    return AssessmentOut(
        modelVersion=card.full_version,
        riskLevel=level,
        riskScore=score,
        confidenceScore=confidence,
        explanation=json.dumps(explanation, ensure_ascii=False, separators=(",", ":")),
        assessedAtUtc=now,
        qualityFlag=quality,
    )
