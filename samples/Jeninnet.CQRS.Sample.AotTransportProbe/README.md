# Jeninnet.CQRS.Sample.AotTransportProbe

Trim/AOT probe for **one** first-party transport. The project selects exactly one transport
project reference and one registration branch at build time, so the linker sees only that
provider:

```powershell
dotnet publish samples/Jeninnet.CQRS.Sample.AotTransportProbe -f net11.0 -c Release -r win-x64 `
  -p:Transport=HTTP -p:PublishAot=true
```

`Transport` accepts `HTTP`, `RABBITMQ`, `KAFKA`, `AWS`, `AZURESERVICEBUS`, `GOOGLEPUBSUB`, `GRPC`,
`MQTT`, `NATS`, `REDIS`, `SIGNALR`, or `INMEMORY`. The default is `HTTP` with trim analysis only
(`PublishAot=false`, `PublishTrimmed=true`).

The probe registers the transport and builds the service provider. It deliberately does not connect
to a broker; the claim is about the trim/AOT graph of the transport package, not about the
availability or AOT support of a remote service.

`scripts/aot/publish-transport-probe.ps1` runs one probe and reports `IL2xxx`/trim warnings.
`scripts/aot/check-transport-matrix.ps1` checks that every first-party transport has an owned row in
the [AOT guide](../../docs/guides/aot.md).
