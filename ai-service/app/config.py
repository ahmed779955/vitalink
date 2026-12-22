"""Runtime settings, read from environment variables (see .env.example)."""
from __future__ import annotations

import os
from dataclasses import dataclass
from pathlib import Path


def _bool(value: str | None, default: bool) -> bool:
    if value is None or value == "":
        return default
    return value.strip().lower() in {"1", "true", "yes", "on"}


@dataclass(frozen=True)
class Settings:
    model_card_path: Path = Path("model/model_card.json")
    backend_base_url: str = "https://localhost:7254"
    backend_api_key: str = ""
    backend_verify_tls: bool = True
    intake_api_key: str = ""
    outbox_path: Path = Path("data/outbox.jsonl")
    dead_letter_path: Path = Path("data/dead_letter.jsonl")
    outbox_replay_seconds: float | None = 10.0  # None disables the background replay loop
    backend_backoff_seconds: float = 0.5

    @classmethod
    def from_env(cls) -> "Settings":
        replay = os.getenv("OUTBOX_REPLAY_SECONDS", "10")
        return cls(
            model_card_path=Path(os.getenv("MODEL_CARD_PATH", "model/model_card.json")),
            backend_base_url=os.getenv("BACKEND_BASE_URL", "https://localhost:7254"),
            backend_api_key=os.getenv("BACKEND_API_KEY", ""),
            backend_verify_tls=_bool(os.getenv("BACKEND_VERIFY_TLS"), True),
            intake_api_key=os.getenv("INTAKE_API_KEY", ""),
            outbox_path=Path(os.getenv("OUTBOX_PATH", "data/outbox.jsonl")),
            dead_letter_path=Path(os.getenv("DEAD_LETTER_PATH", "data/dead_letter.jsonl")),
            outbox_replay_seconds=float(replay) if replay and float(replay) > 0 else None,
            backend_backoff_seconds=float(os.getenv("BACKEND_BACKOFF_SECONDS", "0.5")),
        )
