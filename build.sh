#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PROPS=()
for var in BattleTechDir BattleTechManaged ModTekLib; do
  if [ -n "${!var:-}" ]; then
    PROPS+=("-p:${var}=${!var}")
  fi
done
DIST="$ROOT/dist"
rm -rf "$DIST"
OUT="$DIST/build/ModOptions"
dotnet build "$ROOT/src/ModOptions/ModOptions.csproj" -c Release -o "$OUT" --no-incremental -nologo "${PROPS[@]}"
STAGE="$DIST/stage/ModOptions/ModOptions"
mkdir -p "$STAGE"
cp "$OUT/ModOptions.dll" "$ROOT/ModOptions/mod.json" "$ROOT/ModOptions/README.md" "$ROOT/LICENSE" "$STAGE/"
if [ -d "$ROOT/profiles" ]; then cp -r "$ROOT/profiles" "$STAGE/"; fi
VER="$(python3 -c "import json; print(json.load(open('$ROOT/ModOptions/mod.json'))['Version'])")"
ZIP="$DIST/ModOptions-$VER.zip"
(cd "$DIST/stage/ModOptions" && zip -qr "$ZIP" ModOptions)
sha256sum "$ZIP"
