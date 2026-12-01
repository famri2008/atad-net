#!/usr/bin/env sh
# ATAD — restore from a backup zip. Stop the app first. A pre-restore backup is taken automatically.
set -e
[ -n "$1" ] || { echo "usage: restore.sh <backup.zip>"; exit 1; }
FILE="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
DIR="$(cd "$(dirname "$0")" && pwd)"
if [ -x "$DIR/Atad.Web" ]; then cd "$DIR"; exec ./Atad.Web restore "$FILE"; fi
cd "$DIR/.."; exec dotnet run --project src/Atad.Web -- restore "$FILE"
