#!/usr/bin/env sh
# ATAD — create an extra administrator. Password from ATAD_NEW_ADMIN_PASSWORD, otherwise a one-time password is printed.
set -e
[ -n "$1" ] || { echo "usage: create-admin.sh <username>"; exit 1; }
DIR="$(cd "$(dirname "$0")" && pwd)"
if [ -x "$DIR/Atad.Web" ]; then cd "$DIR"; exec ./Atad.Web create-admin "$1"; fi
cd "$DIR/.."; exec dotnet run --project src/Atad.Web -- create-admin "$1"
