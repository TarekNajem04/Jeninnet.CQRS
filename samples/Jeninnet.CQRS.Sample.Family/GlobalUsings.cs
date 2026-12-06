//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System.Globalization;
global using Jeninnet.Assertions;
global using Jeninnet.CQRS;
global using Jeninnet.CQRS.Extensions;
global using Jeninnet.CQRS.Interfaces;
global using Jeninnet.CQRS.Sample.Family;
global using Jeninnet.FileQuery;
global using Jeninnet.FileQuery.Enums;
global using Jeninnet.Localization.Abstractions;
global using Jeninnet.Localization.Core.Extensions;
global using Jeninnet.Localization.Providers.Json.Extensions;
global using Jeninnet.Validation;
global using Jeninnet.Validation.Abstractions;
global using Jeninnet.Validation.Fluent;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
global using Microsoft.Extensions.Logging;
global using FileQueryEngine = Jeninnet.FileQuery.FileQuery;
