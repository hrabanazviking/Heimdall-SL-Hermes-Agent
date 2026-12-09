#!/usr/bin/env bash
# Heimdall — ONE-TIME Second Life credential store (run on purplelongship).
#
# Prompts once for the SL first name, last name and password (password
# hidden), and stores them in Kista — Volmarr's own encrypted
# credential vault (~/ai/ember/kista, GitHub runafreyjasdottir/kista
# head 54e31f1090). Kista encrypts at rest with Fernet; the vault key
# lives at <KISTA_DIR>/.vault_key (mode 600, owner-only), so later
# logins need no typing. Heimdall uses its OWN Kista vault directory,
# ~/.config/heimdall/kista — separate from any house vault.
# The password passes to Kista through an environment variable
# (Kista's --password-env), never the command line, never a file.
# Field map of the single entry "heimdall-sl" (credential type):
#   username = SL first name | notes = SL last name | password = SL password
set -u
umask 077

KISTA_PY="$HOME/ai/ember/kista/scripts/credstore.py"
export KISTA_DIR="$HOME/.config/heimdall/kista"
SERVICE="heimdall-sl"

kista() { python3 "$KISTA_PY" "$@"; }

cleanup() { unset FIRST LAST PW PW2 KISTA_PW V1 V2 V3 RAW FIELDS; }
trap cleanup EXIT

if [ ! -f "$KISTA_PY" ]; then
  echo "Kista not found ($KISTA_PY) — deployment incomplete."
  exit 1
fi

mkdir -p "$KISTA_DIR"
chmod 700 "$KISTA_DIR"
kista init > /dev/null || { echo "Kista vault could not be initialized."; exit 1; }
chmod 700 "$KISTA_DIR"

printf "Second Life first name: "
read -r FIRST
printf "Second Life last name (Resident if the account has none): "
read -r LAST
printf "Second Life password (typing stays hidden): "
read -r -s PW
printf "\n"
printf "Second Life password again, to be sure: "
read -r -s PW2
printf "\n"

if [ -z "$FIRST" ] || [ -z "$LAST" ] || [ -z "$PW" ]; then
  echo "All three fields are needed — nothing was stored."
  exit 1
fi
if [ "$PW" != "$PW2" ]; then
  echo "The two password typings do not match — nothing was stored."
  exit 1
fi
unset PW2

export KISTA_PW="$PW"
kista add --force "$SERVICE" --username "$FIRST" --notes "$LAST" \
  --password-env KISTA_PW > /dev/null || { unset KISTA_PW; echo "Kista refused the store — nothing else was changed."; exit 1; }
unset KISTA_PW

# Verify by reading everything back and comparing in memory only.
RAW=$(kista get "$SERVICE") || exit 1
mapfile -t FIELDS < <(printf "%s" "$RAW" | python3 -c "import json,sys; e=json.load(sys.stdin); print(e.get('username','')); print(e.get('notes','')); print(e.get('password',''))") || exit 1
V1="${FIELDS[0]:-}"; V2="${FIELDS[1]:-}"; V3="${FIELDS[2]:-}"
if [ "$V1" = "$FIRST" ] && [ "$V2" = "$LAST" ] && [ "$V3" = "$PW" ]; then
  echo "Stored and verified — Kista now holds the Second Life credentials."
  echo "From now on, log in with no typing:  ~/heimdall/login.sh"
  exit 0
fi
echo "Read-back did not match what was typed — do NOT trust this store; nothing else was changed."
exit 1
