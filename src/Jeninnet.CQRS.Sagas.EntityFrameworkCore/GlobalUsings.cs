//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System.Data.Common;
global using System.Linq.Expressions;
global using System.Reflection;
global using System.Text;
global using System.Text.Json;
global using Jeninnet.CQRS.Administration;
global using Jeninnet.CQRS.Durability.EntityFrameworkCore;
global using Jeninnet.CQRS.Extensions;
global using Jeninnet.CQRS.Retention;
global using Jeninnet.CQRS.RoutingSlips;
global using Jeninnet.CQRS.Sagas;
global using Jeninnet.CQRS.Sagas.Extensions;
global using Jeninnet.CQRS.Serialization;
global using Jeninnet.CQRS.Tenancy;
global using Microsoft.EntityFrameworkCore;
global using Microsoft.EntityFrameworkCore.Metadata.Builders;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.DependencyInjection.Extensions;
global using Microsoft.Extensions.Options;
