//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using Jeninnet.Assertions;
global using Jeninnet.Assertions.MSTest;
global using Jeninnet.CQRS;
global using Jeninnet.CQRS.Extensions;
global using Jeninnet.CQRS.Interfaces;
global using Jeninnet.CQRS.Sample.MovieManagement;
global using Jeninnet.CQRS.Sample.MovieManagement.Domain;
global using Jeninnet.CQRS.Sample.MovieManagement.Features;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Actors;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Languages;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Movies;
global using Jeninnet.CQRS.Sample.MovieManagement.Features.Posters;
global using Jeninnet.CQRS.Sample.MovieManagement.Infrastructure;
global using Jeninnet.CQRS.Validation.Extensions;
global using Jeninnet.Validation;
global using Jeninnet.Validation.Abstractions;
global using Jeninnet.Validation.Fluent;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.Logging;
global using Microsoft.VisualStudio.TestTools.UnitTesting;
