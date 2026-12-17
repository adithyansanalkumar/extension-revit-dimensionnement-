#!/usr/bin/env bash
# Builds DimAerau.dll for every Revit year and packages the installable ZIP.
#
#   scripts/build.sh                 # all years: 2022 2023 2024 2025 2026
#   scripts/build.sh 2022 2025       # only these years
#
# Output:
#   dist/DIM-Aerau-<version>/        (LISEZMOI.txt, INSTALLER.cmd, DimAerau.bundle/...)
#   dist/DIM-Aerau-<version>.zip     (what you send to users)
#
# Works on Linux (cloud), macOS and Windows (Git Bash) with the .NET 8 SDK.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJ="$ROOT/src/DimAerau/DimAerau.csproj"
YEARS=("$@")
[ ${#YEARS[@]} -eq 0 ] && YEARS=(2022 2023 2024 2025 2026)

VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$PROJ" | head -1)"
[ -n "$VERSION" ] || { echo "Version introuvable dans $PROJ" >&2; exit 1; }

NAME="DIM-Aerau-$VERSION"
OUT="$ROOT/dist/$NAME"
BUNDLE="$OUT/DimAerau.bundle"
rm -rf "$OUT" "$ROOT/dist/$NAME.zip"
mkdir -p "$BUNDLE/Contents"

fill() { sed "s/{{VERSION}}/$VERSION/g" "$1" > "$2"; }

for Y in "${YEARS[@]}"; do
  echo "== Revit $Y"
  dotnet build "$PROJ" -c Release -p:RevitVersion="$Y" -nologo -v:q
  BIN="$ROOT/src/DimAerau/bin/Release/$Y"
  DST="$BUNDLE/Contents/$Y"
  mkdir -p "$DST"
  cp "$BIN/DimAerau.dll" \
     "$BIN/Microsoft.Web.WebView2.Core.dll" \
     "$BIN/Microsoft.Web.WebView2.Wpf.dll" \
     "$BIN/runtimes/win-x64/native/WebView2Loader.dll" "$DST/"
  [ -f "$BIN/DimAerau.deps.json" ] && cp "$BIN/DimAerau.deps.json" "$DST/"
  cp "$ROOT/packaging/DimAerau.addin" "$DST/"
done

fill "$ROOT/packaging/PackageContents.xml" "$BUNDLE/PackageContents.xml"
fill "$ROOT/packaging/INSTALLER.cmd"       "$OUT/INSTALLER.cmd"
fill "$ROOT/packaging/LISEZMOI.txt"        "$OUT/LISEZMOI.txt"

if command -v zip >/dev/null 2>&1; then
  (cd "$ROOT/dist" && zip -qr "$NAME.zip" "$NAME")
else
  python3 - "$ROOT/dist" "$NAME" <<'PY'
import os, sys, zipfile
base, name = sys.argv[1], sys.argv[2]
with zipfile.ZipFile(os.path.join(base, name + ".zip"), "w", zipfile.ZIP_DEFLATED) as z:
    for d, _, files in os.walk(os.path.join(base, name)):
        for f in files:
            p = os.path.join(d, f)
            z.write(p, os.path.relpath(p, base))
PY
fi

echo
echo "OK  dist/$NAME.zip"
