//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Diagnostics;
using Jeninnet.CQRS.Interfaces;
using Jeninnet.CQRS.Sample.CliDiagnostics;

var description = new SampleDiagnostics().Describe();

Console.WriteLine($"{description.ApplicationName}: {description.Handlers.Count} handler(s), {description.Routes.Count} route(s)");
foreach(var handler in description.Handlers) {
    Console.WriteLine($"  {handler.Kind}: {handler.Handler} -> {handler.Message}");
}

foreach(var component in description.Components) {
    Console.WriteLine($"  {component.Kind}: {component.Name} [{component.Status}]");
}

namespace Jeninnet.CQRS.Sample.CliDiagnostics {
    public sealed record PlaceOrder(string Id) : ICommand<string>;

    public sealed class PlaceOrderHandler : ICommandHandler<PlaceOrder, string> {
        public Task<string> HandleAsync(PlaceOrder command, CancellationToken cancellationToken) =>
            Task.FromResult(command.Id);
    }

    public sealed class SampleDiagnostics : ICqrsApplicationDiagnostics {
        public CqrsApplicationDescription Describe() => new(
            "CliDiagnosticsSample",
            [
                new CqrsDiagnosticHandler(nameof(PlaceOrderHandler), nameof(PlaceOrder), "String", "command"),
            ],
            [
                new CqrsDiagnosticRoute(nameof(PlaceOrder), "local", [nameof(PlaceOrderHandler)], "Source-generated handler registration."),
                new CqrsDiagnosticRoute("ShipOrder", "transport", ["InMemoryTransport"], "Runtime rider route."),
            ],
            [
                new CqrsDiagnosticComponent("InMemoryTransport", "transport", "registered", "Local development transport."),
                new CqrsDiagnosticComponent("JsonMessageSerializer", "serializer", "registered", "Default JSON wire format."),
                new CqrsDiagnosticComponent("InMemoryOutboxStore", "store", "registered", "Outbox staging is in memory."),
            ],
            []);
    }
}
