"""Per-device sliding history, so window-based models have context. In memory only (rebuilt as data arrives)."""
from __future__ import annotations

import bisect
from collections import OrderedDict
from dataclasses import dataclass
from datetime import datetime


@dataclass(frozen=True)
class BufferEntry:
    t: datetime                 # measuredAtUtc (timezone-aware, UTC)
    values: dict[str, float]    # VitalLink type code -> value in canonical unit
    event_id: str


class ReadingBuffer:
    def __init__(self, max_len: int = 500, max_seen_events: int = 20000) -> None:
        self._max_len = max_len
        self._max_seen = max_seen_events
        self._by_key: dict[str, list[BufferEntry]] = {}
        self._seen: "OrderedDict[str, None]" = OrderedDict()

    def seen(self, event_id: str) -> bool:
        return event_id in self._seen

    def add(self, key: str, entry: BufferEntry) -> bool:
        """Add a reading. Returns False if this eventId was already processed (duplicate delivery)."""
        if entry.event_id in self._seen:
            return False
        self._seen[entry.event_id] = None
        while len(self._seen) > self._max_seen:
            self._seen.popitem(last=False)
        items = self._by_key.setdefault(key, [])
        times = [e.t for e in items]
        items.insert(bisect.bisect_right(times, entry.t), entry)  # keep time order even if data arrives late
        if len(items) > self._max_len:
            del items[: len(items) - self._max_len]
        return True

    def entries(self, key: str) -> list[BufferEntry]:
        return list(self._by_key.get(key, []))

    def with_candidate(self, key: str, entry: BufferEntry) -> list[BufferEntry]:
        """History + a not-yet-stored reading (used by the dry-run /predict endpoint)."""
        items = self.entries(key)
        times = [e.t for e in items]
        items.insert(bisect.bisect_right(times, entry.t), entry)
        return items
