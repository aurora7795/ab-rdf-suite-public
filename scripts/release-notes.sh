#!/usr/bin/env bash
# Prints the release notes for a version, taken from CHANGELOG.md.
# Usage: scripts/release-notes.sh <version>   (for example 0.1.0 or 0.1.0-preview.1, without the leading v)
# A stable version needs its own dated section "## [x.y.z] - YYYY-MM-DD". A prerelease uses its own section
# when there is one and otherwise the [Unreleased] section.
set -euo pipefail
cd "$(dirname "$0")/.."

version="${1:?usage: release-notes.sh <version>}"
section() {
  awk -v want="$1" '
    /^## \[/ { if (on) exit; if (index($0, "## [" want "]") == 1) { on = 1; next } }
    on { print }
  ' CHANGELOG.md
}

notes="$(section "$version")"
if [ -z "${notes//[[:space:]]/}" ] && [[ "$version" == *-* ]]; then
  notes="$(section "Unreleased")"
fi
if [ -z "${notes//[[:space:]]/}" ]; then
  echo "No changelog section found for $version in CHANGELOG.md." >&2
  exit 1
fi
printf '%s\n' "$notes"
