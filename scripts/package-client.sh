#!/usr/bin/env bash
# Publishes a client app as a self-contained single file and archives it.
# Usage: scripts/package-client.sh <Morse|RobinSparql> <win-x64|linux-x64|osx-arm64|osx-x64> <version> <output-dir>
# Produces <output-dir>/AbRdfSuite-<app>-<version>-<rid>.zip (Windows) or .tar.gz (Linux, macOS; keeps the executable bit).
set -euo pipefail
cd "$(dirname "$0")/.."

app="${1:?usage: package-client.sh <app> <rid> <version> <output-dir>}"
rid="${2:?missing rid}"
version="${3:?missing version}"
out="${4:?missing output dir}"

project="src/AbRdfSuite.$app/AbRdfSuite.$app.csproj"
[ -f "$project" ] || { echo "No project $project" >&2; exit 1; }

stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
name="AbRdfSuite-$app-$version-$rid"
mkdir -p "$stage/$name" "$out"

dotnet publish "$project" -c Release -r "$rid" --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=None -p:GenerateDocumentationFile=false -p:Version="$version" \
  -o "$stage/$name"

cp LICENSE THIRD_PARTY_NOTICES.md "$stage/$name/"

out_abs="$(cd "$out" && pwd)"
if [[ "$rid" == win-* ]]; then
  (cd "$stage" && zip -qr "$out_abs/$name.zip" "$name")
else
  tar -C "$stage" -czf "$out_abs/$name.tar.gz" "$name"
fi
ls -l "$out_abs"
