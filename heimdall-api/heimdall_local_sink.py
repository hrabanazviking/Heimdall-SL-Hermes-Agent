"""Local deployment factory for the WYRD world sink (purplelongship).

Deployment glue, not part of the shipped heimdall-api package: the
runtime's sink loader accepts a zero-argument factory, and
SlWyrdBridge requires a PersistentMemoryStore, so the deployed
HEIMDALL_WYRD_SINK points here:

    HEIMDALL_WYRD_SINK=heimdall_local_sink:build_sink

State lives under ~/.local/share/heimdall/ (created on first build).
"""

from pathlib import Path

STATE_DIR = Path.home() / ".local" / "share" / "heimdall"


def build_sink():
    from wyrdforge.bridges.secondlife_bridge import SlWyrdBridge
    from wyrdforge.persistence.memory_store import PersistentMemoryStore

    STATE_DIR.mkdir(parents=True, exist_ok=True)
    store = PersistentMemoryStore(STATE_DIR / "memory.db")
    return SlWyrdBridge(memory_store=store)
