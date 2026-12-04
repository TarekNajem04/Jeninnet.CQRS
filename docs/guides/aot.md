# AOT and Trimming

## Problem

NativeAOT/trimming can break reflection-based discovery and serialization paths.

## What to use

- `Jeninnet.CQRS.Generators` for source-generated handler registration.
- Serializer choices/configuration compatible with trimming/AOT.
- Avoid runtime reflection discovery in AOT deployments.

## Verification

- Run the AOT smoke sample:

```powershell
dotnet publish samples/Jeninnet.CQRS.Sample.AotSmoke/Jeninnet.CQRS.Sample.AotSmoke.csproj -c Release
```

- Run the published executable and confirm the expected output.

## Limits and notes

- EF Core change tracking is reflection-based; follow EF Core compiled-model guidance where relevant.
- Not every package is AOT-safe in the same way; check package-specific notes/ADRs.

## Links

- [Generators](../packages/jeninnet-cqrs-generators.md)
- [AOT smoke sample](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/samples/Jeninnet.CQRS.Sample.AotSmoke)
- [ADR-0004](../adr/ADR-0004-efcore-netstandard2.md)
