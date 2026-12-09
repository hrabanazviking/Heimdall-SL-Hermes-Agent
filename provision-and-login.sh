#!/usr/bin/env bash
# Heimdall — operator provisioning + login (run on purplelongship).
#
# Prompts for the Second Life credentials, keeps them ONLY in this
# shell's environment, and hands them to the Heimdall Core through
# systemd-run's name-only --setenv form (the values never appear in
# any command line, file, or log). The Core also receives NO other
# copy: nothing is written to disk. The script then asks the Core for
# its status / login over the local NDJSON socket and prints only the
# login result — never the credential values.
set -u

export XDG_RUNTIME_DIR="${XDG_RUNTIME_DIR:-/run/user/$(id -u)}"
export DBUS_SESSION_BUS_ADDRESS="${DBUS_SESSION_BUS_ADDRESS:-unix:path=$XDG_RUNTIME_DIR/bus}"

DOTNET="$HOME/.dotnet/dotnet"
CORE_DLL="$HOME/heimdall/core-publish/Heimdall.Core.dll"
export DOTNET_ROOT="$HOME/.dotnet"
UNIT="heimdall-core-login"
CMD_SOCK="/tmp/heimdall.sock"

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

printf "Second Life first name: "
read -r HEIMDALL_SL_FIRST_NAME
printf "Second Life last name (Resident if the account has none): "
read -r HEIMDALL_SL_LAST_NAME
printf "Second Life password (typing stays hidden): "
read -r -s HEIMDALL_SL_PASSWORD
printf "\n"
export HEIMDALL_SL_FIRST_NAME HEIMDALL_SL_LAST_NAME HEIMDALL_SL_PASSWORD

rm -f "$CMD_SOCK" "$CMD_SOCK.events"

if ! systemd-run --user --unit="$UNIT" --collect \
    --setenv=HEIMDALL_SL_FIRST_NAME \
    --setenv=HEIMDALL_SL_LAST_NAME \
    --setenv=HEIMDALL_SL_PASSWORD \
    --setenv=DOTNET_ROOT \
    "$DOTNET" "$CORE_DLL"; then
  echo "Failed to start the Core."
  unset HEIMDALL_SL_FIRST_NAME HEIMDALL_SL_LAST_NAME HEIMDALL_SL_PASSWORD
  exit 1
fi

# Credentials handed over — scrub them from this shell immediately.
unset HEIMDALL_SL_FIRST_NAME HEIMDALL_SL_LAST_NAME HEIMDALL_SL_PASSWORD

for _ in $(seq 1 50); do
  [ -S "$CMD_SOCK" ] && break
  sleep 0.2
done
if [ ! -S "$CMD_SOCK" ]; then
  echo "The Core did not open its command socket. Recent log:"
  journalctl --user -u "$UNIT" -n 20 --no-pager
  exit 1
fi

# Race fix 2026-10-31 (attended session): the report block below is
# login.sh proven poll logic verbatim - wait for the Core own
# startup login to land before sending at most one explicit login.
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
