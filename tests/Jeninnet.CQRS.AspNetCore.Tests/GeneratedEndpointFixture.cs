//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.AspNetCore.Tests;

internal sealed record GeneratedWidgetResult(string Name);

internal sealed record GeneratedWidgetCommand(string Name) : ICommand<GeneratedWidgetResult>;

internal sealed class GeneratedWidgetHandler : ICommandHandler<GeneratedWidgetCommand, GeneratedWidgetResult> {
    public Task<GeneratedWidgetResult> HandleAsync(GeneratedWidgetCommand command, CancellationToken cancellationToken) =>
        Task.FromResult(new GeneratedWidgetResult(command.Name));
}

[CqrsEndpoint(
    typeof(GeneratedWidgetCommand),
    "POST",
    "/generated/widgets",
    Name = "GeneratedCreateWidget",
    Summary = "Creates a generated widget.",
    Description = "Proves compile-time endpoint metadata.",
    Tag = "Widgets",
    AuthorizationPolicy = "widgets:write",
    TenantScoped = true,
    Idempotent = true)]
public static partial class GeneratedWidgetEndpoint;
