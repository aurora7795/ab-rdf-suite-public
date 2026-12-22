#!/usr/bin/env bash
# Pull request check: the PR must add a change fragment under changes/ (see changes/README.md), or say
# "No changelog: <reason>" in its description. It also rejects direct edits to CHANGELOG.md, which cause conflicts.
# Usage: BASE_REF=origin/main PR_BODY="..." scripts/check-change-fragment.sh
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
base="${BASE_REF:-origin/main}"
body="${PR_BODY:-}"

scripts/assemble-changes.py --check

added=$(git diff --name-only --diff-filter=A "$base"...HEAD -- 'changes/*.md' 'changes/manual/*.md' | grep -v '^changes/README.md$' || true)
if echo "$body" | grep -qiE '^[[:space:]]*No changelog:[[:space:]]*[^[:space:]]'; then
  echo "Opted out with 'No changelog:'."
  exit 0
fi
if git diff --name-only "$base"...HEAD | grep -qx 'CHANGELOG.md'; then
  echo "This pull request edits CHANGELOG.md directly. Add a fragment under changes/ instead (see changes/README.md)." >&2
  exit 1
fi
if [ -z "$added" ]; then
  echo "No change fragment added. Add changes/<issue>-<slug>.md (see changes/README.md) or write 'No changelog: <reason>' in the PR description." >&2
  exit 1
fi
echo "Fragments found:"; echo "$added"
