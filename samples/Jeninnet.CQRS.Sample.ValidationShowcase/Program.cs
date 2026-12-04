//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.Assertions;
using Jeninnet.Assertions.MSTest;
using Jeninnet.CQRS.Extensions;
using Jeninnet.CQRS.Interfaces;
using Jeninnet.CQRS.Validation;
using Jeninnet.CQRS.Validation.Extensions;
using Jeninnet.Validation;
using Jeninnet.Validation.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddCqrsByReflection();
builder.Services.AddCqrsValidationBehavior();
builder.Services.AddTransient<IValidator<CreateOrderCommand>, CreateOrderValidator>();
builder.Services.AddTransient<ISyncValidator<CreateOrderCommand>, CreateOrderValidator>();
builder.Services.AddTransient<IAsyncValidator<CreateOrderCommand>, CreateOrderValidator>();
builder.Services.AddTransient<IValidator<CheckNameCommand>, AsyncNameValidator>();
builder.Services.AddTransient<ISyncValidator<CheckNameCommand>, AsyncNameValidator>();
builder.Services.AddTransient<IAsyncValidator<CheckNameCommand>, AsyncNameValidator>();

using var host = builder.Build();
var broker = host.Services.GetRequiredService<ICqrsBroker>();

Console.WriteLine("=== Jeninnet CQRS validation showcase ===");

var threw = false;
try {
    await broker.DispatchAsync<CreateOrderCommand, string>(new CreateOrderCommand(""), default);
}
catch(ValidationException ex) {
    threw = true;
    Console.WriteLine($"[1/3] Validation failed as expected: {ex.Errors.Count} error(s).");
    MSTestAssertions.That(() => ex.Errors.Count.Should().Be(1));
}

MSTestAssertions.That(() => threw.Should().BeTrue());
MSTestAssertions.That(() => CreateOrderHandler.Executions.Should().Be(0));

var result = await broker.DispatchAsync<CreateOrderCommand, string>(new CreateOrderCommand("order-1"), default);
Console.WriteLine($"[2/3] Valid command executed: {result}");
MSTestAssertions.That(() => result.Should().Be("created:order-1"));
MSTestAssertions.That(() => CreateOrderHandler.Executions.Should().Be(1));

var asyncResult = await broker.DispatchAsync<CheckNameCommand, string>(new CheckNameCommand(""), default);
Console.WriteLine("[3/3] Async validator path completed (no duplicate/sync throw).");
MSTestAssertions.That(() => asyncResult.Should().Be("ok"));
MSTestAssertions.That(() => AsyncNameValidator.Calls.Should().Be(1));

Console.WriteLine("=== Validation showcase verified ===");

public sealed record CreateOrderCommand(string Customer) : ICommand<string>;

public sealed class CreateOrderValidator : IValidator<CreateOrderCommand> {
    public ValidationResult Validate(CreateOrderCommand request) {
        return string.IsNullOrWhiteSpace(request.Customer) ? Fail("Customer", "Customer is required.") : ValidationResult.Success;
    }
    public ValidationResult Validate(CreateOrderCommand request, IEnumerable<string>? ruleSets) => Validate(request);
    public ValueTask<ValidationResult> ValidateAsync(CreateOrderCommand request, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(Validate(request));
    public ValueTask<ValidationResult> ValidateAsync(CreateOrderCommand request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default)
        => ValidateAsync(request, cancellationToken);

    private static ValidationResult Fail(string member, string message) {
        var collector = new ValidationErrorCollector();
        collector.Add(new ValidationError(member, message));
        return ValidationResult.FromErrors(collector);
    }
}

public sealed class CreateOrderHandler : ICommandHandler<CreateOrderCommand, string> {
    public static int Executions { get; private set; }
    public Task<string> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken) {
        Executions++;
        return Task.FromResult($"created:{command.Customer}");
    }
}

public sealed record CheckNameCommand(string Name) : ICommand<string>;

public sealed class AsyncNameValidator : IValidator<CheckNameCommand> {
    public static int Calls;
    public ValidationResult Validate(CheckNameCommand request) => throw new AsyncValidatorInvokedSynchronouslyException("async-only");
    public ValidationResult Validate(CheckNameCommand request, IEnumerable<string>? ruleSets) => Validate(request);
    public ValueTask<ValidationResult> ValidateAsync(CheckNameCommand request, CancellationToken cancellationToken = default) {
        Calls++;
        return ValueTask.FromResult(ValidationResult.Success);
    }
    public ValueTask<ValidationResult> ValidateAsync(CheckNameCommand request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default)
        => ValidateAsync(request, cancellationToken);
}

public sealed class CheckNameHandler : ICommandHandler<CheckNameCommand, string> {
    public Task<string> HandleAsync(CheckNameCommand command, CancellationToken cancellationToken) => Task.FromResult("ok");
}
