"""Use the upstream Python SDK over stdio without a project or model service."""
import asyncio
import json
from pathlib import Path
import sys
import tempfile

from jsonschema import Draft202012Validator
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client


async def verify(executable, snapshot):
    schema = Path(__file__).resolve().parents[2] / "schemas/query-v1.schema.json"
    replies = Draft202012Validator(json.loads(schema.read_bytes()))
    with tempfile.TemporaryDirectory() as cwd:
        server = StdioServerParameters(command=str(executable), args=["mcp", str(snapshot)], cwd=cwd)
        async with stdio_client(server) as (reader, writer), ClientSession(reader, writer) as client:
            handshake = await client.initialize()
            tools = (await client.list_tools()).tools
            assert {t.name for t in tools} == {"search", "show", "uses"}
            assert all(t.annotations.readOnlyHint and not t.annotations.openWorldHint for t in tools)

            async def call(tool, **args):
                result = await client.call_tool(tool, arguments=args)
                assert not result.isError, result
                payload = json.loads(result.content[0].text)
                replies.validate(payload)
                assert payload["command"] == tool and payload["state"] == "Success"
                return payload

            page = await call("search", query="kind:class", limit=1)
            assert page["total"] > 1 and len(page["results"]) == 1
            symbol, = page["results"]
            assert (await call("search", query="kind:class", offset=1, limit=1))["results"][0]["id"] != symbol["id"]
            detail = (await call("show", id=symbol["id"]))["detail"]
            assert detail["symbol"]["id"] == symbol["id"]
            await call("uses", id=symbol["id"])
            assert (await client.call_tool("show", arguments={"id": "not-an-id"})).isError
            await client.send_ping()
            print(f"PASS: Python MCP client, stdio {handshake.protocolVersion}, paging and error recovery")


if __name__ == "__main__":
    asyncio.run(verify(*[Path(p).resolve() for p in sys.argv[1:]]))
