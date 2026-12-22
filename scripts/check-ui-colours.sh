#!/usr/bin/env bash
# Fails when a view hard-codes a colour. Colours live in src/AbRdfSuite.Ui/Tokens.axaml and views use the theme resources
# (for example {DynamicResource UiDanger}), so both themes stay consistent. See docs/ui-style.md.
set -euo pipefail
cd "$(dirname "$0")/.."
hits=$(grep -rnE '#[0-9A-Fa-f]{6}([0-9A-Fa-f]{2})?\b|="#[0-9A-Fa-f]{3,4}"' src --include='*.axaml' | grep -v 'src/AbRdfSuite.Ui/Tokens.axaml' || true)
if [ -n "$hits" ]; then
  echo "Hard-coded colours found (use a token from Tokens.axaml):"
  echo "$hits"
  exit 1
fi
echo "No hard-coded colours in views."
