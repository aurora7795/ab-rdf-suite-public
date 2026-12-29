#!/usr/bin/env bash
# Fails when a tracked file contains a private IPv4 address, an internal host name or an absolute
# local home path. Use placeholders instead (for example http://fuseki.example:3030) and put real
# endpoints in environment variables. See docs/backend.md.
# Intentional exceptions go in scripts/private-hosts-allowlist.txt, one extended regex per line,
# matched against the "path:line:text" of a hit.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

patterns=(
  '(^|[^0-9.])10\.[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}([^0-9]|$)'
  '(^|[^0-9.])172\.(1[6-9]|2[0-9]|3[01])\.[0-9]{1,3}\.[0-9]{1,3}([^0-9]|$)'
  '(^|[^0-9.])192\.168\.[0-9]{1,3}\.[0-9]{1,3}([^0-9]|$)'
  '(^|[^0-9.])169\.254\.[0-9]{1,3}\.[0-9]{1,3}([^0-9]|$)'
  '[A-Za-z0-9-]+\.(lan|home\.arpa|internal|corp|intranet)([^A-Za-z0-9-]|$)'
  '[A-Za-z0-9-]+\.local(:[0-9]+)?(/|[^A-Za-z0-9-]|$)'
  '/(Users|home)/[A-Za-z0-9_.-]+/'
)
allow='^$'
if [ -f scripts/private-hosts-allowlist.txt ]; then
  allow=$(grep -vE '^\s*(#|$)' scripts/private-hosts-allowlist.txt | paste -sd'|' - || true)
  [ -n "$allow" ] || allow='^$'
fi

found=0
regex=$(IFS='|'; echo "${patterns[*]}")
while IFS= read -r hit; do
  case "$hit" in
    scripts/check-private-hosts.sh:*|scripts/private-hosts-allowlist.txt:*) continue ;;
  esac
  # Placeholder home paths such as /home/runner and /Users/you are fine.
  if echo "$hit" | grep -qE '/(Users|home)/(you|user|name|runner|username|me)/' && \
     ! echo "$hit" | grep -qE "$(IFS='|'; echo "${patterns[*]:0:6}")"; then
    continue
  fi
  if echo "$hit" | grep -qE "$allow"; then continue; fi
  echo "$hit"
  found=1
done < <(git ls-files -z | xargs -0 grep -nIE "$regex" 2>/dev/null || true)

if [ "$found" -ne 0 ]; then
  echo
  echo "Private addresses, internal host names or local home paths found (see above)."
  echo "Use placeholders such as http://fuseki.example:3030 and environment variables instead."
  exit 1
fi
echo "No private hosts found."
