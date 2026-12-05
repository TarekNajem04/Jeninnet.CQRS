# Jeninnet.CQRS.Sample.DevHost

Loopback-only local development host with a live message inspector.

```bash
dotnet run --project samples/Jeninnet.CQRS.Sample.DevHost/Jeninnet.CQRS.Sample.DevHost.csproj -c Release
```

- Inspector: `http://127.0.0.1:5088/`
- JSON snapshot: `GET /api/inspect`
- Send echo command: `POST /api/commands/echo` with `{"value":"hello"}`
- Advance fake time: `POST /api/time/advance?seconds=30`
- Replay dead letter: `POST /api/dead-letters/{key}/replay`

The host uses the in-memory transport and scheduler. State is process-local and is not a production
administration surface. It refuses non-loopback binds unless the caller explicitly allows them.
