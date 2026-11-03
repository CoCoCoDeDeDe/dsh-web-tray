#!/usr/bin/env bash
# Build release/DSHWebTray.exe with the csc.exe that ships with Windows.
#
# csc.exe cannot use a \\wsl.localhost path as its working directory, so a
# repo that lives inside WSL is staged to a Windows temp directory first.
set -euo pipefail

ROOT="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"

build_in() {
  local dir="$1"
  ( cd "$dir" && cmd.exe /c build.cmd )
}

if [[ "$ROOT" != /mnt/* ]]; then
  WIN_TEMP="$(powershell.exe -NoProfile -Command '$env:TEMP' | tr -d '\r')"
  STAGE="$(wslpath -u "$WIN_TEMP")/dsh-web-tray-build"
  rm -rf "$STAGE"
  mkdir -p "$STAGE"
  cp -r "$ROOT/src" "$ROOT/bin" "$ROOT/windows" "$ROOT/build.cmd" "$STAGE"/
  build_in "$STAGE"
  mkdir -p "$ROOT/release"
  cp "$STAGE/release/DSHWebTray.exe" "$ROOT/release/DSHWebTray.exe"
else
  build_in "$ROOT"
fi

echo "built $ROOT/release/DSHWebTray.exe"
