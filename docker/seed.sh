#!/usr/bin/env bash
# Loads docker/data/test-dataset.ttl into the default graph of both stores. Safe to repeat: it replaces the default graph.
# Usage: docker/seed.sh [fuseki-base-url] [oxigraph-base-url]
set -euo pipefail
cd "$(dirname "$0")"
fuseki=${1:-http://localhost:3030}
oxigraph=${2:-http://localhost:7879}

wait_for() { # url
  for _ in $(seq 1 60); do
    curl -fsS -o /dev/null --max-time 3 "$1" && return 0
    sleep 1
  done
  echo "Timed out waiting for $1" >&2
  return 1
}

wait_for "$fuseki/\$/ping"
wait_for "$oxigraph/query?query=ASK%7B%7D"

curl -fsS -X PUT -H 'Content-Type: text/turtle' --data-binary @data/test-dataset.ttl "$fuseki/ds/data?default" -o /dev/null
curl -fsS -X PUT -H 'Content-Type: text/turtle' --data-binary @data/test-dataset.ttl "$oxigraph/store?default" -o /dev/null
echo "Seeded $fuseki/ds and $oxigraph"
