# Jeninnet.CQRS.Serialization.MessagePack

MessagePack message format for the Jeninnet CQRS pipeline.

## When to use

- Use this package when the wire format for messages must be this serializer's format.
- Do not add it unless you need this specific format; core JSON defaults may already be enough.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Serialization.MessagePack --version 1.0.0-preview.3
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `MessagePack`

## Package guide

﻿# Jeninnet.CQRS.Serialization.MessagePack

MessagePack wire format for `Jeninnet.CQRS`, negotiated by the envelope content type
`application/x-msgpack`.

```csharp
builder.Services.AddCqrsMessagePackSerialization();

[MessagePackObject]
public sealed record OrderCreated([property: Key(0)] Guid OrderId, [property: Key(1)] int Version);
```

The package registers `MessagePackMessageSerializer` as an additional `MessageSerializerFormat`;
it does **not** replace the default `System.Text.Json` serializer. Consumers resolve
`IMessageSerializerRegistry` or `TransportMessageReader`, and the envelope content type selects
the reader; payloads without a content type keep using the default JSON format.

## Resolver and AOT

The default options are `MessagePackSerializerOptions.Standard`. MessagePack's standard resolver
discovers source-generated formatters for `[MessagePackObject]` types, so the annotated contract
is native-AOT safe. Configure a custom resolver through
`MessagePackMessageSerializerOptions.Serializer` when the application owns one:

```csharp
builder.Services.AddCqrsMessagePackSerialization(options => {
    options.Serializer = MessagePackSerializerOptions.Standard.WithResolver(new MyGeneratedResolver());
});
```

For contractless contracts, `ContractlessStandardResolver` works but relies on reflection; supply
a source-generated resolver (or annotate the contracts) before publishing with trimming or AOT.
MessagePack is a binary format: consumers must use `application/x-msgpack`, not the JSON reader.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Contracts](../packages/jeninnet-cqrs-contracts.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Serialization.MessagePack/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Serialization.MessagePack)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Serialization.MessagePack/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
