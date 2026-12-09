#!/usr/bin/env bash
# Heimdall — Second Life login with NO typing (run on purplelongship).
#
# Reads the SL credentials from Kista — Volmarr's own encrypted
# credential vault (~/ai/ember/kista; Heimdall's own vault directory
# is ~/.config/heimdall/kista — see store-sl-credentials.sh) — keeps
# them only in this shell's environment, and hands them to the
# Heimdall Core exactly like the manual provisioning script does:
# systemd-run's name-only --setenv form, so the values never appear
# in any command line, file, or log.
# Prints only the login result — never the credential values.
# If nothing is stored yet, refuses cleanly: no Core start, no
# network attempt. Manual fallback: ~/heimdall/provision-and-login.sh
set -u

export XDG_RUNTIME_DIR="${XDG_RUNTIME_DIR:-/run/user/$(id -u)}"
export DBUS_SESSION_BUS_ADDRESS="${DBUS_SESSION_BUS_ADDRESS:-unix:path=$XDG_RUNTIME_DIR/bus}"

DOTNET="$HOME/.dotnet/dotnet"
CORE_DLL="$HOME/heimdall/core-publish/Heimdall.Core.dll"
export DOTNET_ROOT="$HOME/.dotnet"
UNIT="heimdall-core-login"
CMD_SOCK="/tmp/heimdall.sock"

KISTA_PY="$HOME/ai/ember/kista/scripts/credstore.py"
export KISTA_DIR="$HOME/.config/heimdall/kista"
SERVICE="heimdall-sl"

kista() { python3 "$KISTA_PY" "$@"; }

cleanup() { unset HEIMDALL_SL_FIRST_NAME HEIMDALL_SL_LAST_NAME HEIMDALL_SL_PASSWORD RAW FIELDS; }
trap cleanup EXIT

if [ ! -x "$DOTNET" ] || [ ! -f "$CORE_DLL" ]; then
  echo "Heimdall Core build not found ($CORE_DLL) — deployment incomplete."
  exit 1
fi

if systemctl --user is-active --quiet "$UNIT.service"; then
  echo "A Heimdall Core instance ($UNIT) is already running — not starting a second one."
  echo "Status:  systemctl --user status $UNIT"
  echo "Stop it: systemctl --user stop $UNIT"
  exit 0
fi

if [ ! -f "$KISTA_PY" ]; then
  echo "Kista not found ($KISTA_PY) — deployment incomplete."
  exit 1
fi

if ! RAW=$(kista get "$SERVICE" 2>/dev/null); then
  echo "No stored Second Life credentials yet."
  echo "Store them once with: ~/heimdall/store-sl-credentials.sh"
  exit 1
fi
mapfile -t FIELDS < <(printf "%s" "$RAW" | python3 -c "import json,sys; e=json.load(sys.stdin); print(e.get('username','')); print(e.get('notes','')); print(e.get('password',''))")
unset RAW
HEIMDALL_SL_FIRST_NAME="${FIELDS[0]:-}"
HEIMDALL_SL_LAST_NAME="${FIELDS[1]:-}"
HEIMDALL_SL_PASSWORD="${FIELDS[2]:-}"
unset FIELDS
if [ -z "$HEIMDALL_SL_FIRST_NAME" ] || [ -z "$HEIMDALL_SL_LAST_NAME" ] || [ -z "$HEIMDALL_SL_PASSWORD" ]; then
  echo "No stored Second Life credentials yet."
  echo "Store them once with: ~/heimdall/store-sl-credentials.sh"
  exit 1
fi
export HEIMDALL_SL_FIRST_NAME HEIMDALL_SL_LAST_NAME HEIMDALL_SL_PASSWORD

rm -f "$CMD_SOCK" "$CMD_SOCK.events"

if ! systemd-run --user --unit="$UNIT" --collect \
    --setenv=HEIMDALL_SL_FIRST_NAME \
    --setenv=HEIMDALL_SL_LAST_NAME \
    --setenv=HEIMDALL_SL_PASSWORD \
    --setenv=DOTNET_ROOT \
    "$DOTNET" "$CORE_DLL"; then
  echo "Failed to start the Core."
  exit 1
fi

# Credentials handed over — scrub them from this shell immediately.
cleanup

for _ in $(seq 1 50); do
  [ -S "$CMD_SOCK" ] && break
  sleep 0.2
done
if [ ! -S "$CMD_SOCK" ]; then
  echo "The Core did not open its command socket. Recent log:"
  journalctl --user -u "$UNIT" -n 20 --no-pager
  exit 1
fi

python3 - <<'PYEOF'
import json, socket, sys, time

def ask(payload, timeout=15):
    s = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    s.settimeout(timeout)
    s.connect("/tmp/heimdall.sock")
    f = s.makefile("rwb")
    f.write((json.dumps(payload) + "\n").encode())
    f.flush()
    line = f.readline().decode("utf-8", "replace").strip()
    s.close()
    return json.loads(line)

def logged_in_status():
    try:
        st = ask({"id": "op-status", "cmd": "status"}, timeout=10)
    except Exception:
        return None
    if st.get("status") == "ok" and (st.get("result") or {}).get("logged_in"):
        return st["result"]
    return None

def announce(result):
    print("LOGIN OK — in world as", result.get("agent_name") or "the agent account")
    if result.get("region"):
        print("Region:", result["region"])

# The Core attempts a startup login on its own when credentials are in
# its environment (bounded at 30 s). Poll for that attempt to land
# first — a second login command sent while one is in flight makes
# the grid client cancel/refuse BOTH attempts.
deadline = time.time() + 45
while time.time() < deadline:
    result = logged_in_status()
    if result is not None:
        announce(result)
        sys.exit(0)
    time.sleep(1)

# No attempt in flight any more: one explicit login, whose reply
# carries the grid's own answer (success, or its refusal message).
reply = ask({"id": "op-login", "cmd": "login"}, timeout=75)
if reply.get("status") == "ok" and (reply.get("result") or {}).get("logged_in"):
    result = logged_in_status() or reply["result"]
    announce(result)
    sys.exit(0)

error = str(reply.get("error") or reply)
if "in progress" in error.lower():
    # An attempt is somehow still flying — give it its window too.
    deadline = time.time() + 45
    while time.time() < deadline:
        result = logged_in_status()
        if result is not None:
            announce(result)
            sys.exit(0)
        time.sleep(1)

print("LOGIN DID NOT SUCCEED —", error)
sys.exit(1)
PYEOF
rc=$?
echo
if [ $rc -eq 0 ]; then
  echo "The Core keeps running as user unit $UNIT — you stay in world."
else
  echo "The Core is still running as user unit $UNIT (not logged in)."
fi
echo "Log out and stop it with: systemctl --user stop $UNIT"
exit $rc
