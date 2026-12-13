# Jeninnet.CQRS.Cli.Tests

Behavioral tests for the `Jeninnet.CQRS.Cli` developer tool. They cover admin commands, schema
export and compatibility checks, AsyncAPI projection, project scaffolding, upgrade checks, and the
offline developer helpers.

```powershell
dotnet test tests/Jeninnet.CQRS.Cli.Tests/Jeninnet.CQRS.Cli.Tests.csproj -c Release
```

The suite is self-contained and does not need a broker or database container.
