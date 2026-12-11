//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System.Globalization;
global using System.Text.RegularExpressions;
global using Jenin.FontAwesome.Blazor;
global using Jenin.FontAwesome.Blazor.Components;
global using Jeninnet.CQRS;
global using Jeninnet.CQRS.AspNetCore;
global using Jeninnet.CQRS.Extensions;
global using Jeninnet.CQRS.HealthChecks.Extensions;
global using Jeninnet.CQRS.Interfaces;
global using Jeninnet.CQRS.Sample.MovieManagement;
global using Jeninnet.CQRS.Sample.MovieManagement.Components;
global using Jeninnet.CQRS.Sample.MovieManagement.Domain;
global using Jeninnet.CQRS.Sample.MovieManagement.Features;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Actors;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Languages;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Movies;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Posters;
global using Jeninnet.CQRS.Sample.MovieManagement.Infrastructure;
global using Jeninnet.CQRS.Validation.Extensions;
global using Jeninnet.FileQuery;
global using Jeninnet.FileQuery.Enums;
global using Jeninnet.Localization.Abstractions;
global using Jeninnet.Localization.Core.Extensions;
global using Jeninnet.Localization.Providers.Json.Extensions;
global using Jeninnet.Validation;
global using Jeninnet.Validation.Abstractions;
global using Jeninnet.Validation.Fluent;
global using Microsoft.AspNetCore.Components;
global using Microsoft.AspNetCore.Components.Forms;
global using Microsoft.AspNetCore.Components.Web;
global using Microsoft.AspNetCore.Diagnostics.HealthChecks;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.DependencyInjection.Extensions;
global using Microsoft.Extensions.Localization;
global using FileQueryEngine = Jeninnet.FileQuery.FileQuery;
