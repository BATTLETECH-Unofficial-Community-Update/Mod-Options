#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BATTLETECH_DIR="${BattleTechDir:-}"
BATTLETECH_MANAGED="${BattleTechManaged:-}"
MODTEK_LIB="${ModTekLib:-}"

usage() {
  cat <<EOF
Usage: ./build.sh [options]
  -d, --battletech-dir <path>   Game install folder (or BattleTech.app on macOS)
  -m, --managed <path>          Explicit Managed DLL folder
  -t, --modtek-lib <path>       Explicit Mods/ModTek/lib folder
  -h, --help                    Show this help
Environment variables BattleTechDir, BattleTechManaged, and ModTekLib are also supported.
EOF
}

while [ "$#" -gt 0 ]; do
  case "$1" in
    -d|--battletech-dir) BATTLETECH_DIR="${2:?missing path}"; shift 2 ;;
    -m|--managed)        BATTLETECH_MANAGED="${2:?missing path}"; shift 2 ;;
    -t|--modtek-lib)     MODTEK_LIB="${2:?missing path}"; shift 2 ;;
    -h|--help)           usage; exit 0 ;;
    *) echo "Unknown argument: $1" >&2; usage >&2; exit 1 ;;
  esac
done

PROPS=()
[ -n "$BATTLETECH_DIR" ]     && PROPS+=("-p:BattleTechDir=$BATTLETECH_DIR")
[ -n "$BATTLETECH_MANAGED" ] && PROPS+=("-p:BattleTechManaged=$BATTLETECH_MANAGED")
[ -n "$MODTEK_LIB" ]         && PROPS+=("-p:ModTekLib=$MODTEK_LIB")

DIST="$ROOT/dist"
rm -rf "$DIST"
OUT="$DIST/build/ModOptions"
dotnet build "$ROOT/src/ModOptions/ModOptions.csproj" -c Release -o "$OUT" --no-incremental -nologo "${PROPS[@]}"

STAGE="$DIST/ModOptions"
mkdir -p "$STAGE"
cp "$OUT/ModOptions.dll" "$ROOT/ModOptions/mod.json" "$ROOT/ModOptions/README.md" "$ROOT/LICENSE" "$STAGE/"
rm -rf "$DIST/build"
if [ -d "$ROOT/profiles" ]; then cp -r "$ROOT/profiles" "$STAGE/"; fi
if [ -d "$ROOT/ModOptions/localization" ]; then cp -r "$ROOT/ModOptions/localization" "$STAGE/"; fi

if command -v python3 >/dev/null 2>&1; then
  VER="$(python3 -c "import json,sys; print(json.load(open(sys.argv[1]))['Version'])" "$ROOT/ModOptions/mod.json")"
else
  VER="$(sed -n 's/.*"Version"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$ROOT/ModOptions/mod.json" | head -n 1)"
fi

ZIP="$DIST/ModOptions-$VER.zip"
if command -v zip >/dev/null 2>&1; then
  (cd "$DIST" && zip -qr "$ZIP" ModOptions)
elif command -v python3 >/dev/null 2>&1; then
  python3 -c "import os,sys,zipfile; root=sys.argv[1]; out=sys.argv[2]
with zipfile.ZipFile(out,'w',zipfile.ZIP_DEFLATED) as z:
  for dp,_,fs in os.walk(os.path.join(root,'ModOptions')):
    for fn in sorted(fs):
      p=os.path.join(dp,fn); z.write(p, os.path.relpath(p, root).replace(os.sep,'/'))" "$DIST" "$ZIP"
else
  echo "Error: need 'zip' or 'python3' to package $ZIP" >&2
  exit 1
fi

if command -v sha256sum >/dev/null 2>&1; then
  sha256sum "$ZIP"
elif command -v shasum >/dev/null 2>&1; then
  shasum -a 256 "$ZIP"
else
  echo "Built $ZIP"
fi
