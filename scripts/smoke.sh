#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PLATFORM="${1:-macos}"

if [[ "$PLATFORM" != "macos" ]]; then
  printf 'smoke.sh supports native macOS smoke runs; use smoke.ps1 on Windows.\n' >&2
  exit 2
fi

APP="$ROOT/artifacts/exports/macos-arm64-development/ThreeKingdom.app"
[[ -d "$APP" ]] || { printf 'Missing macOS app. Run ./scripts/export.sh macos development first.\n' >&2; exit 1; }
EXECUTABLE="$APP/Contents/MacOS/$(plutil -extract CFBundleExecutable raw -o - "$APP/Contents/Info.plist")"
[[ -f "$EXECUTABLE" && -x "$EXECUTABLE" ]] || { printf 'No executable found in %s\n' "$APP" >&2; exit 1; }
"$EXECUTABLE" --headless -- --smoke-test
printf 'macOS arm64 smoke build launched successfully.\n'
