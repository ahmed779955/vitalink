# VitalLink AI Service (plug-in model host)

A small FastAPI service that **analyzes** measurements with the team's model and **sends the result to the backend**.
It does not create alerts and does not publish hardware commands: the backend owns alerts (docs/04).

```text
Simulator / (later) ESP32 via MQTT --> AI service --POST /api/ai/assessments--> Backend (alerts, DB) --> Web app
                                       model plugs in here
```
Until the real model arrives it runs a **statistical placeholder** (`stat-baseline`, rolling z-score). It is NOT a trained model and is labelled as such in every assessment (`modelVersion = stat-baseline@0.1.0`).

## Quick start (Windows PowerShell, Python 3.10+)
```powershell
cd ai-service
python -m venv .venv
.venv\Scripts\Activate.ps1
pip install -r requirements.txt
pytest -q                                   # 31 tests
copy .env.example .env                      # then edit BACKEND_API_KEY (= backend user-secret Ai:ApiKey)
python -m app.validate model/model_card.json
uvicorn app.main:create_app --factory --port 8000 --env-file .env
```
Open http://localhost:8000/docs . The backend must be running (`https://localhost:7254`); `BACKEND_VERIFY_TLS=false` is for the local dev certificate only.

## Endpoints
| Method | Route | Purpose |
|---|---|---|
| GET | /health | status, active model, outbox size |
| GET | /model/info | features, window, decision policy of the loaded model |
| POST | /predict | dry run: assess one reading, store nothing, send nothing (use it to try a new model) |
| POST | /ingest | body = backend `POST /api/measurements` body. Assesses, then forwards `{eventId, isReanalysis:false, measurement, assessment}` to the backend. 202 accepted, 200 duplicate |
| POST | /outbox/drain | retry queued deliveries now (also runs every `OUTBOX_REPLAY_SECONDS`) |
`/ingest` and `/predict` require `X-Api-Key` when `INTAKE_API_KEY` is set.

## Plugging in the real model (when your friend sends it)
1. Put his files in `ai-service/model/` (weights, scaler, his `requirements` pins).
2. Create/replace `model/model_card.json` (start from `model_card.sklearn.example.json` or `model_card.python_module.example.json`). The card says which features, in which order, how many readings per window, thresholds.
3. Choose the adapter:
   - **sklearn** (e.g. Isolation Forest saved with joblib, one reading at a time): set `model_path`.
   - **python_module** (LSTM/autoencoder/anything): he writes `model/vitalink_model.py` from `model/templates/vitalink_model_template.py` (two functions: `load`, `predict`).
4. Install his pinned dependencies into the venv (a joblib/pickle file only loads reliably with the SAME scikit-learn version).
5. `python -m app.validate model/model_card.json` must print `RESULT: OK` (WARN lines need an answer from him).
6. Restart the service. Done: nothing else in the system changes.

## Decision policy (important for safety)
An unsupervised anomaly means "unusual pattern", not "dangerous". By default an anomaly becomes **Warning** only. **Critical** is produced only if the card sets `decision.critical_score_at_or_above` (a choice the supervisor must review). Missing features, too little history, or sensor/data-quality problems never invent a risk level: they yield `Normal` with a reason in `explanation`, and quality problems/model errors set `qualityFlag = true` (the backend stores them but opens no alert).

## Reliability
Retries with backoff; if the backend is down the payload is kept in `data/outbox.jsonl` and re-sent later with the **same eventId** (the backend is idempotent). Permanent rejections (400/404/409/422) go to `data/dead_letter.jsonl`. Duplicate events (QoS 1 redelivery) are ignored. Logs contain event IDs and status codes only, never readings or patient data.

## Limits (be honest in the defense)
- The placeholder is not AI. Nothing here proves model accuracy; `app.validate` only proves the model loads and runs.
- History buffers are in memory per device (rebuilt after a restart; models needing long windows return "insufficient data" until refilled).
- MQTT input is not implemented yet (Phase 10); today the simulator posts to `/ingest`.
