//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System.Collections.Generic;
global using System.Runtime.CompilerServices;
global using Jeninnet.Assertions;
global using Jeninnet.CQRS.Batch;
global using Jeninnet.CQRS.Interfaces;
global using Jeninnet.CQRS.Observers;
global using Jeninnet.CQRS.Polyfills;
global using Jeninnet.CQRS.Recurring;
global using Jeninnet.CQRS.Sagas;
global using Jeninnet.CQRS.Scheduling;
global using Jeninnet.CQRS.Serialization;
global using Jeninnet.CQRS.Transports;
global using Microsoft.Extensions.DependencyInjection;
global using Microsoft.Extensions.DependencyInjection.Extensions;
global using Microsoft.Extensions.Logging;
global using Microsoft.Extensions.Options;
