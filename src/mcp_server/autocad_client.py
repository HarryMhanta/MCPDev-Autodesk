"""Async TCP client for the AutoCAD MCP plugin."""

from __future__ import annotations

import asyncio
import json
import os
import uuid
from typing import Any


class AutoCADClientError(Exception):
    """Raised when the AutoCAD plugin returns an error or is unreachable."""


class AutoCADClient:
    """JSON-over-TCP client with auto-reconnect."""

    def __init__(
        self,
        host: str | None = None,
        port: int | None = None,
        token: str | None = None,
        timeout: float = 30.0,
    ) -> None:
        self.host = host or os.environ.get("AUTOCAD_MCP_HOST", "127.0.0.1")
        self.port = int(port or os.environ.get("AUTOCAD_MCP_PORT", "8081"))
        self.token = token or os.environ.get("AUTOCAD_MCP_TOKEN", "")
        self.timeout = timeout
        self._reader: asyncio.StreamReader | None = None
        self._writer: asyncio.StreamWriter | None = None
        self._lock = asyncio.Lock()

    async def connect(self) -> None:
        if self._writer is not None and not self._writer.is_closing():
            return
        self._reader, self._writer = await asyncio.wait_for(
            asyncio.open_connection(self.host, self.port),
            timeout=self.timeout,
        )

    async def close(self) -> None:
        if self._writer is not None:
            self._writer.close()
            try:
                await self._writer.wait_closed()
            except OSError:
                pass
        self._reader = None
        self._writer = None

    async def ping(self) -> dict[str, Any]:
        return await self.execute("ping", {})

    async def execute(self, command: str, params: dict[str, Any]) -> dict[str, Any]:
        async with self._lock:
            last_error: Exception | None = None
            for attempt in range(2):
                try:
                    await self.connect()
                    return await self._send(command, params)
                except (ConnectionError, asyncio.IncompleteReadError, OSError) as exc:
                    last_error = exc
                    await self.close()
                    if attempt == 0:
                        continue
                    raise AutoCADClientError(
                        f"Cannot connect to AutoCAD plugin at {self.host}:{self.port}. "
                        "Ensure AutoCAD is running and the MCP plugin is loaded."
                    ) from exc

            raise AutoCADClientError("Unexpected client failure") from last_error

    async def _send(self, command: str, params: dict[str, Any]) -> dict[str, Any]:
        if self._writer is None or self._reader is None:
            raise AutoCADClientError("Not connected to AutoCAD plugin")

        request = {
            "Id": str(uuid.uuid4()),
            "Command": command,
            "Params": params,
            "Token": self.token,
        }
        payload = (json.dumps(request) + "\n").encode("utf-8")
        self._writer.write(payload)
        await self._writer.drain()

        raw = await asyncio.wait_for(self._reader.readline(), timeout=self.timeout)
        if not raw:
            raise ConnectionError("AutoCAD plugin closed the connection")

        response = json.loads(raw.decode("utf-8-sig"))
        success = response.get("success")
        if success is None:
            success = response.get("Success")
        if not success:
            message = response.get("error") or response.get("Error") or "Unknown plugin error"
            raise AutoCADClientError(str(message))

        data = response.get("data")
        if data is None:
            data = response.get("Data")
        if not isinstance(data, dict):
            return {"result": data}
        return data
