#!/usr/bin/env bash
# HB-9 staged launcher: mirrors run.sh, starts bridge_alchemy.py.
# Plain detached process, no service. Used only at the coordinated swap.
set -eu
DIR="$HOME/heimdall/bridge"
TIP="$(tailscale ip -4 | head -1)"
export HEIMDALL_BRIDGE_OLLAMA_URL="http://$TIP:11434"
export HEIMDALL_BRIDGE_FEED_HOST="$TIP"
export HEIMDALL_BRIDGE_FEED_PORT="${HEIMDALL_BRIDGE_FEED_PORT:-8797}"
export HEIMDALL_BRIDGE_MODEL="${HEIMDALL_BRIDGE_MODEL:-gemma4-e4b-heretic}"
export HEIMDALL_BRIDGE_DIR="$DIR"
export ALCHEMY_MIND_WAIT_S="${ALCHEMY_MIND_WAIT_S:-90}"
if [ -f "$DIR/bridge.pid" ] && kill -0 "$(cat "$DIR/bridge.pid")" 2>/dev/null; then
  echo "a bridge is already running (pid $(cat "$DIR/bridge.pid")) - stop it first"
  exit 1
fi
setsid nohup "$HOME/forges/tvav-venv/bin/python" "$DIR/bridge_alchemy.py" >> "$DIR/bridge.out" 2>&1 &
echo $! > "$DIR/bridge.pid"
echo "alchemy bridge started (pid $!)"
