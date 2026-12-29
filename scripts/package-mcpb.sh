#!/usr/bin/env bash
# Builds the Claude Desktop bundle (.mcpb) of abrdf-mcp: a self-contained single-file server and a manifest (#271).
# Usage: scripts/package-mcpb.sh <win-x64|osx-arm64|osx-x64|linux-x64> <version> <output-dir>
# Produces <output-dir>/AbRdfSuite-mcp-<version>-<rid>.mcpb, a zip with manifest.json at its root.
set -euo pipefail
cd "$(dirname "$0")/.."

rid="${1:?usage: package-mcpb.sh <rid> <version> <output-dir>}"
version="${2:?missing version}"
out="${3:?missing output dir}"

# Claude Desktop runs on macOS and Windows only; the Linux bundle exists for the smoke test and for other MCPB hosts.
ext=""
case "$rid" in
  win-*) platform="win32"; ext=".exe" ;;
  osx-*) platform="darwin" ;;
  linux-*) platform="linux" ;;
  *) echo "Unknown rid $rid" >&2; exit 1 ;;
esac
numversion="${version%%-*}"

stage="$(mktemp -d)"
trap 'rm -rf "$stage"' EXIT
mkdir -p "$stage/server" "$out"

dotnet publish src/AbRdfSuite.Mcp/AbRdfSuite.Mcp.csproj -c Release -r "$rid" --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=None -p:GenerateDocumentationFile=false -p:Version="$version" \
  -o "$stage/server"
rm -f "$stage"/server/*.pdb "$stage"/server/*.xml
chmod +x "$stage/server/abrdf-mcp$ext"

# MCPB versions are plain semantic versions; the preview suffix is kept in the file name and the description.
sed -e "s|@VERSION@|$version|g" -e "s|@EXT@|$ext|g" -e "s|@PLATFORM@|$platform|g" packaging/mcpb/manifest.json.in > "$stage/manifest.json"
cp assets/icons/morse.png "$stage/icon.png"
cp LICENSE THIRD_PARTY_NOTICES.md "$stage/"
python3 -c 'import json,sys; json.load(open(sys.argv[1]))' "$stage/manifest.json"

out_abs="$(cd "$out" && pwd)"
name="AbRdfSuite-mcp-$version-$rid"
rm -f "$out_abs/$name.mcpb"
(cd "$stage" && zip -qr -X "$out_abs/$name.mcpb" manifest.json icon.png LICENSE THIRD_PARTY_NOTICES.md server)
echo "package-mcpb: $out_abs/$name.mcpb ($numversion)"
