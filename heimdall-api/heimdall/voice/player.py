"""System audio player — Galdr's mouth on the bridge host.

Phase 4 (doc 05 §4.2 / §4.4): the out-of-world voice loop renders
her sentences on the mind side and *plays* them on the bridge
host. This is the production player for that playback step: one
sentence file at a time, through the host's own audio stack, via
an external player binary (``ffplay`` — it decodes the catalog
renderer's MP3-in-WAV files, which PulseAudio's ``paplay`` will
not).

The player implements the pipeline's duck-typed protocol (see
:mod:`heimdall.voice.pipeline`):

- ``play(text, audio, utterance_id=, sentence_index=, on_sound=)``
  blocks until the file has played to completion and returns
  ``None`` — the protocol's whole-sentence signal. ``audio`` is
  the renderer's output *file path*.
- ``cancel()`` kills the in-flight playback immediately; the
  interrupted ``play`` then returns how many characters had
  actually played — never more. The estimate is the played
  fraction of the file's measured duration (``ffprobe``); when
  the duration cannot be measured, the report is conservatively
  ``0``: unmeasured speech is not claimed as said (doc 05 §4.4,
  played-prefix accounting).
- ``flush()`` drops any in-flight audio (the barge-in follow-up).
- ``current_played()`` reports ``(sentence_index, played_chars)``
  for the barge-in controller's played frontier, or ``None``.

Fail honestly, like the renderer: a missing player binary or a
missing audio file raises :class:`VoicePlaybackError` before any
sound is claimed, and a player process that dies mid-sentence
raises rather than reporting the sentence as played. The
subprocess runner, the duration prober, the binary lookup, and
the clock are all injectable — tests never touch real audio
hardware. Standard library only, like the rest of the seam.
"""
from __future__ import annotations

import os
import shutil
import subprocess
import threading
import time
from collections.abc import Callable
from pathlib import Path
from typing import Any

FFPLAY_BINARY = "ffplay"
FFPROBE_BINARY = "ffprobe"


class VoicePlaybackError(RuntimeError):
    """Raised when playback cannot honestly happen or finish."""


def _subprocess_runner(argv: list[str]) -> Any:
    return subprocess.Popen(
        argv, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL
    )


def _ffprobe_prober(path: str) -> float | None:
    """Measure a file's duration in seconds; None if unmeasurable."""
    probe = shutil.which(FFPROBE_BINARY)
    if probe is None:
        return None
    try:
        out = subprocess.run(
            [
                probe,
                "-v", "error",
                "-show_entries", "format=duration",
                "-of", "default=noprint_wrappers=1:nokey=1",
                path,
            ],
            capture_output=True, text=True, timeout=15, check=True,
        )
        return float(out.stdout.strip())
    except Exception:
        return None


class SystemAudioPlayer:
    """Blocking sentence player over the host audio stack."""

    def __init__(
        self,
        *,
        binary: str = FFPLAY_BINARY,
        runner: Callable[[list[str]], Any] | None = None,
        prober: Callable[[str], float | None] | None = None,
        which: Callable[[str], str | None] | None = None,
        clock: Callable[[], float] | None = None,
        poll_interval: float = 0.02,
    ) -> None:
        self._binary = binary
        self._runner = runner or _subprocess_runner
        self._prober = prober or _ffprobe_prober
        self._which = which or shutil.which
        self._clock = clock or time.monotonic
        self._poll_interval = float(poll_interval)
        self._lock = threading.Lock()
        self._proc: Any = None
        self._cancelled = False
        self._index: int | None = None
        self._text_len = 0
        self._duration: float | None = None
        self._started_at: float | None = None
        self._final_played: int | None = None

    # -- playback ------------------------------------------------------
    def play(
        self,
        text: str,
        audio: Any,
        utterance_id: str | None = None,
        sentence_index: int | None = None,
        on_sound: Any = None,
    ) -> int | None:
        """Play one sentence file to completion; see module docs.

        ``on_sound`` is accepted for protocol completeness; this
        player produces sound, it does not hear it (the hearing
        side is the turn detector's), so the callback is unused.
        """
        path = str(audio)
        if not Path(path).is_file():
            raise VoicePlaybackError(
                f"audio file not found: {path} — refusing to "
                "report unplayed speech as played"
            )
        binary_path = self._which(self._binary)
        if binary_path is None:
            raise VoicePlaybackError(
                f"player binary {self._binary!r} not found on "
                "this host — cannot play, will not pretend to"
            )
        self._ensure_session_env()
        duration = self._prober(path)
        argv = [
            binary_path,
            "-nodisp", "-autoexit", "-loglevel", "error",
            path,
        ]
        with self._lock:
            self._cancelled = False
            self._index = sentence_index
            self._text_len = len(text)
            self._duration = duration
            self._started_at = self._clock()
            self._final_played = None
        proc = self._runner(argv)
        with self._lock:
            self._proc = proc
        try:
            deadline = self._deadline(duration)
            while True:
                rc = proc.poll()
                if rc is not None:
                    if self._was_cancelled():
                        return self._finish_partial()
                    if rc != 0:
                        raise VoicePlaybackError(
                            f"player exited {rc} while playing "
                            f"{path} — sentence not played in full"
                        )
                    with self._lock:
                        self._final_played = self._text_len
                    return None
                if self._was_cancelled():
                    self._kill(proc)
                    return self._finish_partial()
                if deadline is not None and self._clock() > deadline:
                    self._kill(proc)
                    raise VoicePlaybackError(
                        f"player did not finish {path} within "
                        "its time budget — killed, not claimed"
                    )
                time.sleep(self._poll_interval)
        finally:
            with self._lock:
                if self._proc is proc:
                    self._proc = None

    # -- barge-in surface -----------------------------------------------
    def cancel(self) -> None:
        """Stop in-flight playback now; play() reports the prefix."""
        with self._lock:
            self._cancelled = True
            proc = self._proc
        if proc is not None:
            self._kill(proc)

    def flush(self) -> None:
        """Drop any buffered / in-flight audio (post-cancel)."""
        with self._lock:
            proc = self._proc
        if proc is not None:
            self._kill(proc)

    def current_played(self) -> tuple[int | None, int] | None:
        with self._lock:
            if self._index is None or self._started_at is None:
                return None
            if self._final_played is not None:
                return self._index, self._final_played
            return self._index, self._played_estimate_locked()

    # -- internals ---------------------------------------------------------
    def _played_estimate_locked(self) -> int:
        """Chars honestly played so far (caller holds the lock)."""
        if self._duration is None or self._duration <= 0:
            # Unmeasurable duration: claim nothing (doc 05 §4.4).
            return 0
        if self._started_at is None:
            return 0
        elapsed = max(0.0, self._clock() - self._started_at)
        fraction = min(1.0, elapsed / self._duration)
        return int(self._text_len * fraction)

    def _finish_partial(self) -> int:
        with self._lock:
            played = self._played_estimate_locked()
            self._final_played = played
            return played

    def _was_cancelled(self) -> bool:
        with self._lock:
            return self._cancelled

    def _deadline(self, duration: float | None) -> float | None:
        if duration is None:
            return None
        return self._clock() + max(30.0, duration * 3.0 + 10.0)

    @staticmethod
    def _kill(proc: Any) -> None:
        try:
            proc.kill()
        except Exception:
            pass
        wait = getattr(proc, "wait", None)
        if callable(wait):
            try:
                wait(timeout=5)
            except Exception:
                pass

    @staticmethod
    def _ensure_session_env() -> None:
        # A headless / service process may lack the user-session
        # address the audio stack is reached through; the runtime
        # dir follows the uid convention on every modern distro.
        if not os.environ.get("XDG_RUNTIME_DIR"):
            os.environ["XDG_RUNTIME_DIR"] = f"/run/user/{os.getuid()}"
