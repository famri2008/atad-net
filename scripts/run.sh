#!/usr/bin/env sh
# ATAD — start the web app (portable / loopback). Usage: ./run.sh [--demo]
set -e
DIR="$(cd "$(dirname "$0")" && pwd)"
if [ "$1" = "--demo" ]; then export ATAD_Seed__DemoData=true; fi
if [ -x "$DIR/Atad.Web" ]; then cd "$DIR"; exec ./Atad.Web; fi          # inside a publish folder
cd "$DIR/.."; exec dotnet run --project src/Atad.Web                     # inside the source tree
