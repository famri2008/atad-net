#!/usr/bin/env sh
# ATAD — apply EF Core migrations / initialise an empty database (safe to repeat).
set -e
DIR="$(cd "$(dirname "$0")" && pwd)"
if [ -x "$DIR/Atad.Web" ]; then cd "$DIR"; exec ./Atad.Web migrate; fi
cd "$DIR/.."; exec dotnet run --project src/Atad.Web -- migrate
