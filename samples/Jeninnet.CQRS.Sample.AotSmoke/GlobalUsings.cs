//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System.Security.Cryptography;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using Jeninnet.CQRS;
global using Jeninnet.CQRS.DeadLetters;
global using Jeninnet.CQRS.DeferredDelivery;
global using Jeninnet.CQRS.Encryption;
global using Jeninnet.CQRS.Extensions;
global using Jeninnet.CQRS.Interfaces;
global using Jeninnet.CQRS.Outbox;
global using Jeninnet.CQRS.Sample.AotSmoke;
global using Jeninnet.CQRS.Serialization;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
