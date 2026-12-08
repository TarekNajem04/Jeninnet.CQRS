//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System.ComponentModel;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using Jeninnet.CQRS.Administration;
global using Jeninnet.CQRS.Diagnostics;
global using Jeninnet.CQRS.Mcp.Extensions;
global using Jeninnet.CQRS.Polyfills;
global using Jeninnet.CQRS.Schema;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.DependencyInjection.Extensions;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Options;
global using ModelContextProtocol.Protocol;
global using ModelContextProtocol.Server;
