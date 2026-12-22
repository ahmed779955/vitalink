"""TEMPLATE: copy to model/vitalink_model.py and fill in. Use with adapter="python_module" in model_card.json.

Contract (do not rename the two functions):

    load(model_dir)            -> any object (your loaded model + scaler + settings); called ONCE at startup
    predict(model, window)     -> dict

`window` is a list of rows, oldest -> newest (the LAST row is the reading being assessed). Each row is a dict
{feature name: value} using EXACTLY the names in model_card.json -> required_features, in canonical units
(bpm, breaths/min, C, %, mmHg). Build your tensor/array from `required_features` order, not dict order.

`predict` must return:
    {
      "is_anomaly": bool,              # REQUIRED
      "score": float | None,           # HIGHER = MORE anomalous (flip the sign if your model is the opposite)
      "confidence": float | None,      # only if your model truly outputs one; otherwise None
      "quality_issue": bool,           # optional: True if the reading looks like a sensor artifact
      "evidence": str | None           # optional short technical reason (shown to doctors in the alert detail)
    }
Do not put patient identifiers in the output and do not print raw readings (logs must stay free of health data).
"""
from pathlib import Path


def load(model_dir: Path):
    # Example for a PyTorch model saved with torch.save / torch.jit (pin the same torch version in requirements.txt):
    #   import torch
    #   model = torch.jit.load(model_dir / "model.pt", map_location="cpu").eval()
    #   scaler = joblib.load(model_dir / "scaler.joblib")
    #   return {"model": model, "scaler": scaler, "threshold": 0.0}
    raise NotImplementedError("fill in load() with your model")


def predict(model, window: list[dict]) -> dict:
    # x = np.array([[row[f] for f in FEATURES] for row in window], dtype="float32")   # shape (window, n_features)
    # x = model["scaler"].transform(x)
    # with torch.no_grad(): error = float(...)                                         # e.g. reconstruction error
    # return {"is_anomaly": error >= model["threshold"], "score": error, "confidence": None}
    raise NotImplementedError("fill in predict() with your model")
