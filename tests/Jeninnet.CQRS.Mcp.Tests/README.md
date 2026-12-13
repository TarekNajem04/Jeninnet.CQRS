# Jeninnet.CQRS.Mcp.Tests

Tests for the optional read-only MCP operations server. They verify tool/resource discovery,
fail-closed behavior without admin stores, row caps, and the redaction of payloads, headers, tenant
ids, and errors.

```powershell
dotnet test tests/Jeninnet.CQRS.Mcp.Tests/Jeninnet.CQRS.Mcp.Tests.csproj -c Release
```

No external service is required.
