#!/usr/bin/env bash
# Starts an installed abrdf-mcp the way a client does and checks it answers, so a trimming or ReadyToRun problem
# (#273) fails the release run instead of a user's first session. Usage: scripts/smoke-mcp-tool.sh <abrdf-mcp> [demo.nq]
#
# Two paths are checked, because trimming can break each in its own way:
#   - an N-Quads file: the local store, the EQL compiler and the schema listing;
#   - a SPARQL endpoint (a tiny local stand-in): dotNetRdf picks its result parser by MIME type through reflection.
set -euo pipefail

tool="${1:?usage: smoke-mcp-tool.sh <abrdf-mcp> [demo.nq]}"
data="${2:-samples/demo.nq}"
init='{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"smoke","version":"0"}}}'
schema='{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"describe_schema","arguments":{}}}'
eql='{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"run_eql","arguments":{"eql":"LIST ALL_ENTITY_TYPES;"}}}'
sparql='{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"run_sparql","arguments":{"query":"SELECT ?n WHERE { ?s ?p ?n }"}}}'

reply="$(printf '%s\n' "$init" "$schema" "$eql" | env -i PATH=/usr/bin:/bin "$tool" --file "$data")"
grep -q '"protocolVersion"' <<<"$reply" || { echo "smoke: no initialize reply" >&2; echo "$reply" >&2; exit 1; }
grep -q 'entity_types' <<<"$reply" || { echo "smoke: describe_schema failed" >&2; echo "$reply" >&2; exit 1; }
grep -q 'EntityDefinition' <<<"$reply" || { echo "smoke: run_eql failed" >&2; echo "$reply" >&2; exit 1; }

port="$(python3 -c 'import socket; s=socket.socket(); s.bind(("127.0.0.1",0)); print(s.getsockname()[1])')"
python3 - "$port" <<'PY' &
import http.server, sys
BODY = b'{"head":{"vars":["n"]},"results":{"bindings":[{"n":{"type":"literal","value":"smoke-ok"}}]}}'
class Handler(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args): pass
    def respond(self):
        self.send_response(200)
        self.send_header("Content-Type", "application/sparql-results+json")
        self.send_header("Content-Length", str(len(BODY)))
        self.end_headers()
        self.wfile.write(BODY)
    def do_GET(self): self.respond()
    def do_POST(self):
        self.rfile.read(int(self.headers.get("Content-Length", 0)))
        self.respond()
http.server.HTTPServer(("127.0.0.1", int(sys.argv[1])), Handler).serve_forever()
PY
server=$!
trap 'kill "$server" 2>/dev/null || true' EXIT
sleep 1
reply="$(printf '%s\n' "$init" "$sparql" | env -i PATH=/usr/bin:/bin "$tool" --endpoint "http://127.0.0.1:$port/sparql")"
grep -q 'smoke-ok' <<<"$reply" || { echo "smoke: the endpoint path failed" >&2; echo "$reply" >&2; exit 1; }
echo "smoke-mcp-tool: OK"
