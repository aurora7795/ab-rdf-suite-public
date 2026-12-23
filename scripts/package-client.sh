#!/usr/bin/env bash
# Publishes a client app as a self-contained single file and archives it.
# Usage: scripts/package-client.sh <Morse|RobinSparql> <win-x64|linux-x64|osx-arm64|osx-x64> <version> <output-dir>
# Produces <output-dir>/AbRdfSuite-<app>-<version>-<rid>.zip (Windows: exe, icon, install.ps1; macOS: the .app bundle)
# or .tar.gz (Linux: executable, icon, .desktop entry, install.sh).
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

case "$app" in
  Morse) display="Morse"; icon="morse"; comment="Entity workbench for RDF stores" ;;
  RobinSparql) display="RobinSPARQL"; icon="robinsparql"; comment="SPARQL workbench" ;;
  *) echo "Unknown app $app" >&2; exit 1 ;;
esac
exe="AbRdfSuite.$app"
[[ "$rid" == win-* ]] && exe="$exe.exe"
numversion="${version%%-*}"

# Fills the @PLACEHOLDERS@ of a template in packaging/ and writes the result to $2.
fill() {
  sed -e "s|@DISPLAY@|$display|g" -e "s|@ICON@|$icon|g" -e "s|@EXE@|$exe|g" \
      -e "s|@COMMENT@|$comment|g" -e "s|@NUMVERSION@|$numversion|g" -e "s|@EXEC@|$exe|g" "$1" > "$2"
}

out_abs="$(cd "$out" && pwd)"
case "$rid" in
  win-*)
    fill packaging/windows/install.ps1.in "$stage/$name/install.ps1"
    cp "assets/icons/$icon.ico" "$stage/$name/$icon.ico"
    (cd "$stage" && zip -qr "$out_abs/$name.zip" "$name")
    ;;
  linux-*)
    fill packaging/linux/install.sh "$stage/$name/install.sh"
    chmod +x "$stage/$name/install.sh"
    fill packaging/linux/app.desktop.in "$stage/$name/$icon.desktop"
    cp "assets/icons/$icon.png" "$stage/$name/$icon.png"
    tar -C "$stage" -czf "$out_abs/$name.tar.gz" "$name"
    ;;
  osx-*)
    # A .app bundle: double-click to open, drag to Applications. Unsigned and not notarised (see docs/releasing.md).
    bundle="$stage/bundle/$display.app"
    mkdir -p "$bundle/Contents/MacOS" "$bundle/Contents/Resources"
    cp -R "$stage/$name/." "$bundle/Contents/MacOS/"
    mkdir -p "$bundle/Contents/Resources/licences"
    mv "$bundle/Contents/MacOS/LICENSE" "$bundle/Contents/MacOS/THIRD_PARTY_NOTICES.md" "$bundle/Contents/Resources/licences/"
    cp "assets/icons/$icon.icns" "$bundle/Contents/Resources/$icon.icns"
    fill packaging/macos/Info.plist.in "$bundle/Contents/Info.plist"
    chmod +x "$bundle/Contents/MacOS/$exe"
    cp LICENSE THIRD_PARTY_NOTICES.md "$stage/bundle/"
    (cd "$stage/bundle" && zip -qry "$out_abs/$name.zip" .)
    ;;
esac
ls -l "$out_abs"
