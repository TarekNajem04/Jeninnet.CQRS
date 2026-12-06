//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

global using System.Globalization;
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using Jeninnet.Assertions;
global using Jeninnet.Assertions.MSTest;
global using Jeninnet.CQRS.Extensions;
global using Jeninnet.CQRS.Interfaces;
global using Jeninnet.CQRS.Sample.ValidationShowcase;
global using Jeninnet.CQRS.Validation;
global using Jeninnet.CQRS.Validation.Extensions;
global using Jeninnet.Validation;
global using Jeninnet.Validation.Abstractions;
global using Jeninnet.Validation.AspNetCore;
global using Jeninnet.Validation.ClientRules;
global using Jeninnet.Validation.JsonSchema;
global using Jeninnet.Validation.Metadata;
global using Jeninnet.Validation.OpenApi;
global using Microsoft.AspNetCore.Builder;
global using Microsoft.AspNetCore.Http;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Hosting;
