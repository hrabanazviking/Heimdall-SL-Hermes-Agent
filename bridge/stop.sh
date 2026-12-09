#!/usr/bin/env bash
DIR="$HOME/heimdall/bridge"
if [ -f "$DIR/bridge.pid" ]; then
  kill "$(cat "$DIR/bridge.pid")" 2>/dev/null || true
  rm -f "$DIR/bridge.pid"
  echo "bridge stopped"
else
  echo "no pidfile"
fi
