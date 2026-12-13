# Jeninnet.CQRS.Transport.Grpc.Tests

Contract and unit tests for the gRPC transport: server/client publish and consume,
request/response, headers and trace metadata, cancellation, authorization boundaries, and options
validation.

```powershell
dotnet test tests/Jeninnet.CQRS.Transport.Grpc.Tests/Jeninnet.CQRS.Transport.Grpc.Tests.csproj -c Release
```

The in-process gRPC host is created by the suite; no external broker is required.
