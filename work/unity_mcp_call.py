"""Локальный одноразовый MCP-клиент для проверок проекта, без зависимостей."""
import json
import selectors
import subprocess
import sys
import time

request = json.load(sys.stdin)
process = subprocess.Popen(
    ["/Users/vokinsilok/.unity/bin/unity", "mcp", "--project-path", "/Users/vokinsilok/DevGame/apps/unity/DevGame"],
    stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, bufsize=1)
selector = selectors.DefaultSelector()
selector.register(process.stdout, selectors.EVENT_READ)
def send(value):
    process.stdin.write(json.dumps(value) + "\n")
    process.stdin.flush()
def receive(request_id):
    deadline = time.monotonic() + max(60, request.get("arguments", {}).get("timeout", 30) + 30)
    while time.monotonic() < deadline:
        if not selector.select(max(0, deadline - time.monotonic())):
            break
        line = process.stdout.readline()
        if not line:
            break
        try:
            value = json.loads(line)
        except ValueError:
            continue
        if value.get("id") == request_id:
            return value
    raise TimeoutError("MCP_RESPONSE_TIMEOUT")
try:
    send({"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2024-11-05", "capabilities": {}, "clientInfo": {"name": "DevGame-integration", "version": "1.0"}}})
    receive(1)
    send({"jsonrpc": "2.0", "method": "notifications/initialized"})
    send({"jsonrpc": "2.0", "id": 2, "method": "tools/call", "params": request})
    print(json.dumps(receive(2), ensure_ascii=False))
finally:
    process.terminate()
    process.wait(timeout=5)
