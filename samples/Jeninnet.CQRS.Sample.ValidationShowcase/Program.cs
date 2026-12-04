//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Globalization;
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
builder.Services.AddSingleton<IUserNameStore, InMemoryUserNameStore>();
builder.Services.AddScoped<IValidator<CreateOrderCommand>, CreateOrderCommandValidator>();
builder.Services.AddScoped<ISyncValidator<CreateOrderCommand>, CreateOrderCommandValidator>();
builder.Services.AddScoped<IAsyncValidator<CreateOrderCommand>, CreateOrderCommandValidator>();

using var host = builder.Build();
using var scope = host.Services.CreateScope();
var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

Console.WriteLine("=== Jeninnet CQRS validation showcase ===");

// 1) Invalid command: nested + collection errors, handler not called.
CreateOrderHandler.Executions = 0;
var invalid = new CreateOrderCommand("", "not-an-email", 0,
    new AddressDto("", ""),
    [new OrderLineDto("", 0)]);
try {
    await broker.DispatchAsync<CreateOrderCommand, string>(invalid, default);
    throw new InvalidOperationException("Expected validation failure.");
}
catch(ValidationException ex) {
    Console.WriteLine($"[1/4] Invalid command rejected with {ex.Errors.Count} error(s).");
    MSTestAssertions.That(() => ex.Errors.Count.Should().BeGreaterThan(0));
}
MSTestAssertions.That(() => CreateOrderHandler.Executions.Should().Be(0));

// 2) Async uniqueness rule + cancellation.
var cts = new CancellationTokenSource();
cts.Cancel();
var canceled = false;
try {
    await broker.DispatchAsync<CreateOrderCommand, string>(
        new CreateOrderCommand("unique-user", "user@example.com", 1, new AddressDto("Main", "Geleen"), [new OrderLineDto("SKU-1", 1)]),
        cts.Token);
}
catch(OperationCanceledException) {
    canceled = true;
}
Console.WriteLine("[2/4] Cancellation observed by async rule.");
MSTestAssertions.That(() => canceled.Should().BeTrue());

// 3) Valid command executes once.
CreateOrderHandler.Executions = 0;
var created = await broker.DispatchAsync<CreateOrderCommand, string>(
    new CreateOrderCommand("unique-user", "user@example.com", 1, new AddressDto("Main", "Geleen"), [new OrderLineDto("SKU-1", 1)]),
    default);
Console.WriteLine($"[3/4] Valid command executed: {created}");
MSTestAssertions.That(() => created.Should().Be("created:unique-user"));
MSTestAssertions.That(() => CreateOrderHandler.Executions.Should().Be(1));

// 4) Localization: same validation, different culture message.
var previousCulture = CultureInfo.CurrentUICulture;
try {
    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
    var en = await CaptureMessage(broker);
    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
    var ar = await CaptureMessage(broker);
    Console.WriteLine($"[4/4] Localized messages: en='{en}' ar='{ar}'");
    MSTestAssertions.That(() => en.Should().NotBe(ar));
}
finally {
    CultureInfo.CurrentUICulture = previousCulture;
}

Console.WriteLine("=== Validation showcase verified ===");

static async Task<string> CaptureMessage(ICqrsBroker broker) {
    try {
        await broker.DispatchAsync<CreateOrderCommand, string>(
            new CreateOrderCommand("", "user@example.com", 1, new AddressDto("Main", "Geleen"), [new OrderLineDto("SKU-1", 1)]),
            default);
        return "";
    }
    catch(ValidationException ex) {
        return ex.Errors[0].Message ?? ex.Errors[0].MessageId.Id;
    }
}

public sealed record AddressDto(string Street, string City);
public sealed record OrderLineDto(string Sku, int Quantity);
public sealed record CreateOrderCommand(string Customer, string Email, int Quantity, AddressDto Address, IReadOnlyList<OrderLineDto> Lines) : ICommand<string>;

public interface IUserNameStore {
    ValueTask<bool> ExistsAsync(string name, CancellationToken cancellationToken);
}

public sealed class InMemoryUserNameStore : IUserNameStore {
    public ValueTask<bool> ExistsAsync(string name, CancellationToken cancellationToken) => ValueTask.FromResult(false);
}

public sealed class CreateOrderCommandValidator : IValidator<CreateOrderCommand> {
    private readonly IUserNameStore _store;
    public CreateOrderCommandValidator(IUserNameStore store) => _store = store;

    public ValidationResult Validate(CreateOrderCommand request) => ValidateCore(request);
    public ValidationResult Validate(CreateOrderCommand request, IEnumerable<string>? ruleSets) => Validate(request);

    public async ValueTask<ValidationResult> ValidateAsync(CreateOrderCommand request, CancellationToken cancellationToken = default) {
        var core = ValidateCore(request);
        var errors = new List<ValidationError>();
        if(!core.IsValid) errors.AddRange(core.Errors);

        cancellationToken.ThrowIfCancellationRequested();
        if(!string.IsNullOrWhiteSpace(request.Customer) && await _store.ExistsAsync(request.Customer, cancellationToken).ConfigureAwait(false)) {
            errors.Add(new ValidationError("Customer", "Customer already exists."));
        }

        return errors.Count == 0 ? ValidationResult.Success : ToResult(errors);
    }

    public ValueTask<ValidationResult> ValidateAsync(CreateOrderCommand request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default)
        => ValidateAsync(request, cancellationToken);

    private static ValidationResult ValidateCore(CreateOrderCommand request) {
        var errors = new List<ValidationError>();
        if(string.IsNullOrWhiteSpace(request.Customer)) {
            var message = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "اسم العميل مطلوب." : "Customer is required.";
            errors.Add(new ValidationError("Customer", message, "CUSTOMER_REQUIRED"));
        }
        if(string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
            errors.Add(new ValidationError("Email", "A valid email is required.", "EMAIL_INVALID"));
        if(request.Quantity <= 0)
            errors.Add(new ValidationError("Quantity", "Quantity must be greater than zero.", "QTY_INVALID"));
        if(string.IsNullOrWhiteSpace(request.Address.Street))
            errors.Add(new ValidationError("Address.Street", "Street is required.", "STREET_REQUIRED"));
        if(request.Lines.Count == 0)
            errors.Add(new ValidationError("Lines", "At least one line is required.", "LINES_REQUIRED"));
        for(var i = 0; i < request.Lines.Count; i++) {
            if(string.IsNullOrWhiteSpace(request.Lines[i].Sku))
                errors.Add(new ValidationError($"Lines[{i}].Sku", "SKU is required.", "SKU_REQUIRED"));
            if(request.Lines[i].Quantity <= 0)
                errors.Add(new ValidationError($"Lines[{i}].Quantity", "Line quantity must be greater than zero.", "LINE_QTY_INVALID"));
        }
        return errors.Count == 0 ? ValidationResult.Success : ToResult(errors);
    }

    private static ValidationResult ToResult(List<ValidationError> errors) {
        var collector = new ValidationErrorCollector();
        foreach(var e in errors) collector.Add(e);
        return ValidationResult.FromErrors(collector);
    }
}

public sealed class CreateOrderHandler : ICommandHandler<CreateOrderCommand, string> {
    public static int Executions;
    public Task<string> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken) {
        Executions++;
        return Task.FromResult($"created:{command.Customer}");
    }
}
