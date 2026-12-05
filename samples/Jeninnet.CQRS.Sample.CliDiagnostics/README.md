# Jeninnet.CQRS.Sample.CliDiagnostics

Small application assembly used by the `jeninnet-cqrs` CLI sample.

It implements `ICqrsApplicationDiagnostics` so the read-only CLI can show handlers, routes, and
registered components without starting the host.

```bash
dotnet run --project samples/Jeninnet.CQRS.Sample.CliDiagnostics/Jeninnet.CQRS.Sample.CliDiagnostics.csproj -c Release
dotnet run --project src/Jeninnet.CQRS.Cli/Jeninnet.CQRS.Cli.csproj -c Release -- describe --assembly samples/Jeninnet.CQRS.Sample.CliDiagnostics/bin/Release/net10.0/Jeninnet.CQRS.Sample.CliDiagnostics.dll
```
