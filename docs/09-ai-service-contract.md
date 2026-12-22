# 09 - AI Service Integration (plug-and-play model)

The team's AI model is NOT built here. What IS provided and tested: `ai-service/` (FastAPI, 31 passing tests, see its README) and the backend side of the contract below. When the model arrives only `ai-service/model/` changes. Do not rewrite `ai-service/`; extend it only if a documented gate fails, and record the change in docs/PROGRESS.md.

Source notebook (research pipeline, NOT deployable as-is): Isolation Forest + LSTM + statistical primary policy, run on three datasets with different feature sets (6 / 55 / 84 features). Its outputs include `combined_anomaly_score`, `combined_anomaly_flag`, `technical_qc_anomaly_flag`, `anomaly_evidence`, `review_required_flag`, `alert_level`, `anomaly_event_id`. See `MODEL_HANDOFF_CHECKLIST.md` for what the teammate must deliver and decide.

## Data flow (HTTP-only phases)
```text
Simulator --(--via-ai)--> AI service POST /ingest --> model --> POST backend /api/ai/assessments {eventId, isReanalysis:false, measurement, assessment}
Simulator --(default)---> Backend POST /api/measurements --> built-in RuleBased assessor
```
**DECISION (owner, Dec 5): the AI model is the PRIMARY analyzer that opens alerts.** The backend still owns the alert lifecycle (dedup, escalation, recipients, ack/resolve, hardware commands) but ONLY AI assessments trigger alerts by default (`AlertPolicy:Mode = AiPrimary`). Built-in RuleBased assessments are still computed and stored as informational/fallback data. Therefore the normal data path is Simulator -> AI service -> backend; direct `POST /api/measurements` stores the reading (+ rule assessment) but does not by itself open an alert in AiPrimary mode.

Both paths coexist. Phase 10 replaces the simulator->AI hop with MQTT (AI service subscribes) without changing the backend contract.

## Backend work required (extends docs/05)
1. **Measurement types:** seed two extra reference rows: `RespiratoryRate` (breaths/min, sanity 0-100) and `MeanArterialPressure` (mmHg, sanity 0-300). Optional for devices; the UI shows them only when data exists.
2. **`POST /api/ai/assessments`** (key `Ai:ApiKey`, header `X-Api-Key`):
   - If the measurement (`eventId`) is not stored yet, ingest `measurement` through the SAME pipeline as `POST /api/measurements` (validation, unit conversion, device-patient link, built-in RuleBased assessment and its alert processing). If it already exists with an identical payload, only attach the assessment. Different payload -> 409.
   - Store the assessment with `Source = AiModel`, `ModelVersion = assessment.modelVersion` (free text like `rpm-iforest@2026-12-20`), `RiskLevel`, `RiskScore = riskScore`, `ConfidenceScore = confidenceScore` (both nullable, store as given, never invent), `Explanation = assessment.explanation` (short text or JSON; use `nvarchar(max)`).
   - Idempotent on `(measurement, AiModel, modelVersion)`: retry -> 200.
   - **`qualityFlag = true`** (sensor/data-quality problem or model error): store the assessment, NEVER open/update alerts.
   - `isReanalysis = true`: store only, never touch alerts (unchanged rule).
   - Otherwise, if `riskLevel != Normal`, run `AlertService.ProcessAssessment` with the single finding `AI_ANOMALY` (AlertType `AI_ANOMALY`). Same dedup/escalation/recipient rules as docs/04: Warning notifies responsible doctor(s) + patient; Critical rules apply only if the AI actually sends Critical.
   - `riskLevel = Normal` counts toward auto-close of an open `AI_ANOMALY` alert like any normal reading.
3. **Config `AlertPolicy`**: `Mode` = `AiPrimary` (DEFAULT: only `AiModel` assessments open/update alerts; RuleBased stored as informational) | `RulesPrimary` (only RuleBased opens alerts; AI informational) | `Both`. Plus `AiSilenceFallbackSeconds` (default 60, 0 = off): in `AiPrimary`, if a measurement has NO AI assessment within that time (AI service down/slow), the backend runs the RuleBased findings through the alert engine for that measurement and marks the alert `trigger = RuleFallback` so the UI shows the AI was unavailable. Implement as a small BackgroundService (reuse the expiry-service pattern). Mode switch needs no code change: it is the safe fallback if the model produces too many false alerts.
4. Responses: 201 created, 200 duplicate/retry, 400 validation, 401 bad key, 404 unknown device/measurement, 409 payload mismatch, 422 device not linked.
5. The alerts list/detail already show `trigger`/`last assessment`; extend the detail DTO with `{source, modelVersion, riskScore, confidenceScore, explanation}` for each assessment so the UI can show whether an alert came from rules or from the AI model.

## Frontend work required (extends docs/06)
- Alert detail: badge "تحليل تجريبي بالذكاء الاصطناعي" for `AiModel` assessments and "قواعد تجريبية" for `RuleBased`; show model version; render `explanation` safely (parse JSON if possible and display `evidence`, otherwise plain text; never inject HTML).
- Patient details: small "AI analysis" row (latest AI risk level + model version) when an AI assessment exists; show nothing fake when none exists.
- The permanent notice stays: experimental analysis, not clinically validated.

## Simulator work required (extends docs/07)
- Flag `--via-ai http://localhost:8000` (+ `--ai-key` / env `VITALINK_AI_INTAKE_KEY`): send each reading to the AI service `/ingest` instead of the backend. Same payload, same retry/replay behavior (`offline-replay` must also work when the AI service or backend is down; reuse the same `eventId`s).
- Scenarios must include enough warm-up readings (>= 15) before a spike so window-based models can score.

## Gates (Phase 6b in docs/08)
1. `cd ai-service && python -m venv .venv && .venv\Scripts\Activate.ps1 && pip install -r requirements.txt && pytest -q` -> 31 passed.
2. Backend tests for the AI endpoint (idempotent retry, reanalysis stores only, qualityFlag stores only, wrong key 401, AI_ANOMALY alert opens once and dedups; in `AiPrimary` a RuleBased-only critical reading opens NO alert; with the AI silent past `AiSilenceFallbackSeconds` the fallback opens exactly one alert marked `RuleFallback`; `Mode=RulesPrimary` suppresses AI alerts).
3. End-to-end: start API, start `ai-service` (baseline card), run the simulator `--via-ai` with `normal` for 20 readings then `critical-spike`: the backend contains the measurement once, a `RuleBased` and an `AiModel` assessment for it, and the alert center shows the alert(s) with the right badges. Stop the API for 30 s during the run, restart it, and confirm the AI service outbox drains with no duplicates and no lost readings.

## When the real model arrives (the 6-step swap)
Follow `ai-service/README.md` section "Plugging in the real model", run `python -m app.validate`, run the simulator scenarios and review the alert rate (docs: MODEL_HANDOFF_CHECKLIST section 4). If the alert rate is too high, first tune `score_threshold` in the card with the teammate; as a fallback set `AlertPolicy:Mode` to `RulesPrimary`.

## Honest limitations to state in the defense
Anomaly detection is unsupervised: it finds unusual readings, not diseases. No accuracy is claimed until the teammate provides a real evaluation. Until then the placeholder `stat-baseline` is a statistical stand-in and must be presented as such.

## Consequences of AI-primary (be honest in the defense)
- An unsupervised anomaly model flags unusual readings, not dangerous ones: by default it yields Warning. Critical alerts and Pending hardware commands appear only if the model card sets a reviewed `critical_score_at_or_above`. Until then the Critical demo scenario relies on the teammate's threshold (or on `RuleFallback`).
- A model with a high flag rate causes alert fatigue; tune thresholds before the demo.
- No ground-truth evaluation exists yet, so never state accuracy.
