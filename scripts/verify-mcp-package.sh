#!/usr/bin/env bash
# Checks the packed AbRdfSuite.Mcp .NET tool before it is published, or in a dry run (#270).
# Usage: scripts/verify-mcp-package.sh <directory with the packages> <expected version>
# The tool is one small pointer package plus one self-contained package per platform; all share the version.
set -euo pipefail

dir="${1:?usage: verify-mcp-package.sh <dir> <version>}"
version="${2:?usage: verify-mcp-package.sh <dir> <version>}"
fail() { echo "verify-mcp-package: $*" >&2; exit 1; }

pointer="$dir/AbRdfSuite.Mcp.$version.nupkg"
[ -f "$pointer" ] || fail "missing $pointer"

list="$(unzip -Z1 "$pointer")"
for entry in README.md .mcp/server.json tools/any/any/DotnetToolSettings.xml; do
  grep -qx "$entry" <<<"$list" || fail "the pointer package lacks $entry"
done
nuspec="$(unzip -p "$pointer" AbRdfSuite.Mcp.nuspec)"
grep -q "<version>$version</version>" <<<"$nuspec" || fail "nuspec version is not $version"
grep -q '<packageType name="McpServer" />' <<<"$nuspec" || fail "package type McpServer is missing (nuget.org would not list it as an MCP server)"
grep -q '<packageType name="DotnetTool" />' <<<"$nuspec" || fail "package type DotnetTool is missing"
grep -q '<license type="expression">MIT</license>' <<<"$nuspec" || fail "licence expression is not MIT"

# server.json must name this package and this version, and the README must carry the matching mcp-name line.
json="$(unzip -p "$pointer" .mcp/server.json)"
python3 -c '
import json, re, sys
version, readme = sys.argv[1], sys.argv[2]
server = json.load(sys.stdin)
errors = []
if server["version"] != version: errors.append("server.json version %s" % server["version"])
package = server["packages"][0]
if package["identifier"] != "AbRdfSuite.Mcp" or package["registryType"] != "nuget": errors.append("server.json package entry")
if package["version"] != version: errors.append("server.json package version %s" % package["version"])
if "<!-- mcp-name: %s -->" % server["name"] not in readme: errors.append("README lacks the mcp-name line for %s" % server["name"])
if len(server["description"]) > 100: errors.append("description is longer than 100 characters")
if errors: sys.exit("verify-mcp-package: " + "; ".join(errors))
' "$version" "$(unzip -p "$pointer" README.md)" <<<"$json"

settings="$(unzip -p "$pointer" tools/any/any/DotnetToolSettings.xml)"
for rid in win-x64 linux-x64 osx-arm64 osx-x64; do
  grep -q "RuntimeIdentifier=\"$rid\"" <<<"$settings" || fail "the pointer does not name $rid"
  rid_pkg="$dir/AbRdfSuite.Mcp.$rid.$version.nupkg"
  [ -f "$rid_pkg" ] || fail "missing $rid_pkg"
  exe="abrdf-mcp"; [ "$rid" = win-x64 ] && exe="abrdf-mcp.exe"
  rid_list="$(unzip -Z1 "$rid_pkg")" # a variable, not a pipe: grep -q closing the pipe early fails under pipefail
  grep -qx "tools/any/$rid/$exe" <<<"$rid_list" || fail "$rid package lacks $exe"
  # Self-contained: the runtime library is inside, so the tool runs where only the .NET 10 SDK (dnx) is installed.
  grep -Eq "tools/any/$rid/(libcoreclr\.so|libcoreclr\.dylib|coreclr\.dll)" <<<"$rid_list" || fail "$rid package is not self-contained"
  grep -q '\.pdb$' <<<"$(unzip -Z1 "$dir/AbRdfSuite.Mcp.$rid.$version.snupkg")" || fail "$rid symbol package has no .pdb"
done
echo "verify-mcp-package: AbRdfSuite.Mcp $version is OK"
