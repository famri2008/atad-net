#!/usr/bin/env sh
# ATAD — online backup (database + attachments + SHA-256 manifest) to data/backups or --out <directory>.
set -e
DIR="$(cd "$(dirname "$0")" && pwd)"
if [ -x "$DIR/Atad.Web" ]; then cd "$DIR"; exec ./Atad.Web backup "$@"; fi
cd "$DIR/.."; exec dotnet run --project src/Atad.Web -- backup "$@"
