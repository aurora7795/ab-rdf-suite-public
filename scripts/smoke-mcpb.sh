#!/usr/bin/env bash
# Opens a Claude Desktop bundle the way the host does and checks the server answers (#271).
# Usage: scripts/smoke-mcpb.sh <bundle.mcpb> <path to an N-Quads file>
# It unzips the bundle, takes command and args from manifest.json (filling ${__dirname} and ${user_config.*}),
# starts the server and asks it for its tools and for the schema.
set -euo pipefail

bundle="${1:?usage: smoke-mcpb.sh <bundle.mcpb> <file.nq>}"
data="${2:?missing N-Quads file}"
dir="$(mktemp -d)"
trap 'rm -rf "$dir"' EXIT
# On Windows (Git Bash) the Python that runs below needs Windows-style paths.
if command -v cygpath >/dev/null; then dir="$(cygpath -m "$dir")"; data="$(cygpath -m "$data")"; bundle="$(cygpath -m "$bundle")"; fi
py="$(command -v python3 || command -v python)"

"$py" - "$bundle" "$dir" "$data" <<'PY'
import glob, json, os, subprocess, sys, zipfile

bundle, root, data = sys.argv[1], sys.argv[2], sys.argv[3]
zipfile.ZipFile(bundle).extractall(root)  # unzip is not on every runner
for server in glob.glob(f"{root}/server/*"):
    os.chmod(server, 0o755)
manifest = json.load(open(f"{root}/manifest.json"))
assert manifest["server"]["type"] == "binary", "server type"
config = {"store": data, "namespace": "http://example.org/demo#"}
for key, spec in manifest["user_config"].items():
    assert key in config, f"unexpected setting {key}"
def fill(text):
    text = text.replace("${__dirname}", root)
    for key, value in config.items():
        text = text.replace("${user_config.%s}" % key, value)
    assert "${" not in text, f"unfilled placeholder in {text}"
    return text
mcp = manifest["server"]["mcp_config"]
command = [fill(mcp["command"])] + [fill(a) for a in mcp["args"]]
requests = [
    {"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "smoke", "version": "0"}}},
    {"jsonrpc": "2.0", "method": "notifications/initialized"},
    {"jsonrpc": "2.0", "id": 2, "method": "tools/list"},
    {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "describe_schema", "arguments": {}}},
]
result = subprocess.run(command, input="\n".join(json.dumps(r) for r in requests) + "\n", capture_output=True, text=True, timeout=120)
replies = {}
for line in result.stdout.splitlines():
    message = json.loads(line)  # standard output must hold protocol messages only
    replies[message.get("id")] = message
assert 1 in replies and "result" in replies[1], f"no initialize reply: {result.stderr}"
names = [t["name"] for t in replies[2]["result"]["tools"]]
for expected in (t["name"] for t in manifest["tools"]):
    assert expected in names, f"manifest lists {expected} but the server does not offer it"
assert "Person" in replies[3]["result"]["content"][0]["text"], "schema does not mention Person"
print("smoke-mcpb: OK", ", ".join(names))
PY
