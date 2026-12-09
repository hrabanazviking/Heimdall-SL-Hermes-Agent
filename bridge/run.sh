#!/usr/bin/env bash
# Heimdall bridge launcher: plain detached process, no service.
set -eu
DIR="$HOME/heimdall/bridge"
TIP="$(tailscale ip -4 | head -1)"
export HEIMDALL_BRIDGE_OLLAMA_URL="http://$TIP:11434"
export HEIMDALL_BRIDGE_FEED_HOST="$TIP"
export HEIMDALL_BRIDGE_FEED_PORT="${HEIMDALL_BRIDGE_FEED_PORT:-8797}"
export HEIMDALL_BRIDGE_MODEL="${HEIMDALL_BRIDGE_MODEL:-gemma4-e4b-heretic}"
export HEIMDALL_BRIDGE_DIR="$DIR"
if [ -f "$DIR/bridge.pid" ] && kill -0 "$(cat "$DIR/bridge.pid")" 2>/dev/null; then
  echo "bridge already running (pid $(cat "$DIR/bridge.pid"))"
  exit 0
fi
setsid nohup "$HOME/forges/tvav-venv/bin/python" "$DIR/bridge.py" >> "$DIR/bridge.out" 2>&1 &
echo $! > "$DIR/bridge.pid"
echo "bridge started (pid $!)"
