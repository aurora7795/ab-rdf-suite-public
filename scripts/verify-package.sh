#!/usr/bin/env bash
# Checks a packed AbRdfSuite.Ariadne package before it is published, or in a dry run.
# Usage: scripts/verify-package.sh <directory with the .nupkg and .snupkg> <expected version>
set -euo pipefail

dir="${1:?usage: verify-package.sh <dir> <version>}"
version="${2:?usage: verify-package.sh <dir> <version>}"
nupkg="$dir/AbRdfSuite.Ariadne.$version.nupkg"
snupkg="$dir/AbRdfSuite.Ariadne.$version.snupkg"
fail() { echo "verify-package: $*" >&2; exit 1; }

[ -f "$nupkg" ] || fail "missing $nupkg"
[ -f "$snupkg" ] || fail "missing $snupkg"
[ "$(find "$dir" -maxdepth 1 -name '*.nupkg' | wc -l | tr -d ' ')" = 1 ] || fail "expected exactly one .nupkg in $dir"

listing="$(unzip -Z1 "$nupkg")"
for entry in README.md lib/net10.0/AbRdfSuite.Ariadne.dll lib/net10.0/AbRdfSuite.Ariadne.xml \
             lib/net11.0/AbRdfSuite.Ariadne.dll lib/net11.0/AbRdfSuite.Ariadne.xml; do
  grep -qx "$entry" <<<"$listing" || fail "package lacks $entry"
done

nuspec="$(unzip -p "$nupkg" AbRdfSuite.Ariadne.nuspec)"
grep -q "<version>$version</version>" <<<"$nuspec" || fail "nuspec version is not $version"
# The package must carry the MIT licence expression (Directory.Build.props, ADR 0008).
grep -q '<license type="expression">MIT</license>' <<<"$nuspec" || fail "licence expression is not MIT"
grep -q '<repository type="git"' <<<"$nuspec" || fail "no repository metadata (Source Link)"
grep -q 'commit="' <<<"$nuspec" || fail "no repository commit"

unzip -Z1 "$snupkg" | grep -q '\.pdb$' || fail "symbol package has no .pdb"
echo "verify-package: AbRdfSuite.Ariadne $version is OK"
