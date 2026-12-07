# Jeninnet.CQRS.Serialization.NewtonsoftJson

Newtonsoft.Json message format for the Jeninnet CQRS pipeline.

## When to use

- Use this package when the wire format for messages must be this serializer's format.
- Do not add it unless you need this specific format; core JSON defaults may already be enough.

## Install

```powershell
dotnet add package Jeninnet.CQRS.Serialization.NewtonsoftJson --version 1.0.0-preview.2
```

## Target frameworks

`netstandard2.0;net10.0;net11.0`

## Dependencies

Package references:

- `Newtonsoft.Json`

## Package guide

﻿# Jeninnet.CQRS.Serialization.NewtonsoftJson

Newtonsoft.Json wire format for `Jeninnet.CQRS`, negotiated by the envelope content type
`application/x-newtonsoft-json`.

```csharp
builder.Services.AddCqrsNewtonsoftJsonSerialization(options => {
    options.Serializer.NullValueHandling = NullValueHandling.Ignore;
});
```

The package registers `NewtonsoftJsonMessageSerializer` as an additional
`MessageSerializerFormat`; it does **not** replace the default `System.Text.Json` serializer used
by durable stores and outgoing messages. Consumers resolve `IMessageSerializerRegistry` or
`TransportMessageReader` and the transport envelope's `content-type` selects the reader. Payloads
without a content type keep using the default JSON format.

Defaults mirror the web JSON contract (`camelCase` properties, case-insensitive reads, UTC dates)
so a message can move between the default JSON format and Newtonsoft without translation.
Serialization uses `JsonConvert.SerializeObject(message, messageType, settings)` with
`Encoding.UTF8`, so non-ASCII data round-trips losslessly.

## AOT

Newtonsoft.Json is reflection-based. This package is intended for interop with peers and legacy
services; native AOT and aggressive trimming should use the default `System.Text.Json` serializer
or `Jeninnet.CQRS.Serialization.MessagePack` with source-generated formatters.

## Related packages

- [Jeninnet.CQRS](../packages/jeninnet-cqrs.md)
- [Jeninnet.CQRS.Contracts](../packages/jeninnet-cqrs-contracts.md)

## Links

- [Package index](../packages.md)
- [NuGet package](https://www.nuget.org/packages/Jeninnet.CQRS.Serialization.NewtonsoftJson/)
- [Source](https://github.com/TarekNajem04/Jeninnet.CQRS/tree/main/src/Jeninnet.CQRS.Serialization.NewtonsoftJson)
- [Package README](https://github.com/TarekNajem04/Jeninnet.CQRS/blob/main/src/Jeninnet.CQRS.Serialization.NewtonsoftJson/README.md)
- [API reference](xref:Jeninnet.CQRS)
- [Release notes](../releases/v1.0.0-preview.2.md)
