# Develop locally without a broker

## Five commands

```bash
dotnet build
dotnet run --project samples/Jeninnet.CQRS.Sample.DevHost/Jeninnet.CQRS.Sample.DevHost.csproj -c Release
jeninnet-cqrs dev --project samples/Jeninnet.CQRS.Sample.DevHost/Jeninnet.CQRS.Sample.DevHost.csproj
curl http://127.0.0.1:5088/api/inspect
curl -X POST http://127.0.0.1:5088/api/commands/echo -H "content-type: application/json" -d '{"value":"hello"}'
```

The inspector URL is printed by the CLI. Open it in a browser to see consumed, sent, published,
scheduled, and saga messages update live.

## What the inspector shows

- Message kind, type, payload, timestamp, and envelope id.
- Handler outcome and duration for consumed commands/queries.
- Outgoing sends and publications.
- Scheduled messages and saga transitions.
- Dead letters with attempts and the last error; replay from the row.

## Fake time

The dev host registers a mutable `TimeProvider`. `POST /api/time/advance?seconds=30` advances the
clock so deferred/scheduled work becomes due without waiting. The pump remains in-memory.

## Safety

- The host binds to `127.0.0.1` by default.
- `jeninnet-cqrs dev` refuses a non-loopback `--url` unless `--allow-remote` is passed.
- The sample is `IsPackable=false` and is not referenced by production packages.
- In-memory behavior differs from a broker: no durability, no network, no multi-host fan-out.

## Limits

- Not a production administration UI and has no authentication.
- It does not replace OpenTelemetry or health checks.
- State disappears when the host stops.
