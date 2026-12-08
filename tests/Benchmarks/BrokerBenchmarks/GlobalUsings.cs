//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System;
global using System.Net.Sockets;
global using System.Threading;
global using System.Threading.Tasks;
global using BenchmarkDotNet.Attributes;
global using BenchmarkDotNet.Running;
global using Jeninnet.CQRS.Serialization;
global using Jeninnet.CQRS.Transport.RabbitMq;
global using Jeninnet.CQRS.Transports;
global using Microsoft.Extensions.Options;
