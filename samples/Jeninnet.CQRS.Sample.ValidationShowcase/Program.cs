//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:0");

builder.Services.AddCqrs();
builder.Services.AddCqrsMessageSerialization();
builder.Services.AddCqrsValidationBehavior();
builder.Services.AddSingleton<IUserNameStore, InMemoryUserNameStore>();
builder.Services.AddScoped<IValidator<CreateOrderCommand>, CreateOrderCommandValidator>();
builder.Services.AddScoped<ISyncValidator<CreateOrderCommand>, CreateOrderCommandValidator>();
builder.Services.AddScoped<IAsyncValidator<CreateOrderCommand>, CreateOrderCommandValidator>();

var descriptorProvider = new CreateOrderCommandDescriptorProvider();
builder.Services.AddValidationEndpoints();
builder.Services.AddSchemaConstraintsFromValidators(descriptorProvider);
builder.Services.AddOpenApi(options => options.AddSchemaConstraintsFromValidators());

var app = builder.Build();
app.UseExceptionHandler(errorApp => errorApp.Run(async context => {
    var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
    if(feature?.Error is ValidationException ex) {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        var payload = new ValidationProblemPayload(
            "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            "One or more validation errors occurred.",
            400,
            ex.Errors.ToProblemErrors());
        await context.Response.WriteAsJsonAsync(payload, ShowcaseJsonContext.Default.ValidationProblemPayload).ConfigureAwait(false);
        return;
    }

    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new ErrorPayload("Unexpected error."), ShowcaseJsonContext.Default.ErrorPayload).ConfigureAwait(false);
}));

app.MapOpenApi();
app.MapPost("/orders", async (CreateOrderCommand command, ICqrsBroker broker, CancellationToken cancellationToken) => {
    var id = await broker.DispatchAsync<CreateOrderCommand, string>(command, cancellationToken).ConfigureAwait(false);
    return Results.Ok(new OrderCreatedPayload(id));
}).AddRequestValidation<CreateOrderCommand>();

app.MapGet("/schema/create-order", () => Results.Text(ValidationSchemaWriter.WriteToString(descriptorProvider.Describe()), "application/schema+json"));
app.MapGet("/client-rules/create-order", () => {
    var json = ClientRulesWriter.WriteToString([descriptorProvider]);
    return Results.Text(json, "application/json");
});

await app.StartAsync().ConfigureAwait(false);

try {
    using var scope = app.Services.CreateScope();
    var broker = scope.ServiceProvider.GetRequiredService<ICqrsBroker>();

    Console.WriteLine("=== Jeninnet CQRS validation showcase ===");

    // 1) Invalid command: nested + collection errors, handler not called.
    CreateOrderHandler.Executions = 0;
    var invalid = new CreateOrderCommand("", "not-an-email", 0,
        new AddressDto("", ""),
        [new OrderLineDto("", 0)]);
    try {
        await broker.DispatchAsync<CreateOrderCommand, string>(invalid, default).ConfigureAwait(false);
        throw new InvalidOperationException("Expected validation failure.");
    }
    catch(ValidationException ex) {
        Console.WriteLine($"[1/5] Invalid command rejected with {ex.Errors.Count} error(s).");
        MSTestAssertions.That(() => ex.Errors.Count.Should().BeGreaterThan(0));
    }
    MSTestAssertions.That(() => CreateOrderHandler.Executions.Should().Be(0));

    // 2) Async uniqueness rule + cancellation.
    using var cts = new CancellationTokenSource();
    await cts.CancelAsync().ConfigureAwait(false);
    var canceled = false;
    try {
        await broker.DispatchAsync<CreateOrderCommand, string>(
            new CreateOrderCommand("unique-user", "user@example.com", 1, new AddressDto("Main", "Geleen"), [new OrderLineDto("SKU-1", 1)]),
            cts.Token).ConfigureAwait(false);
    }
    catch(OperationCanceledException) {
        canceled = true;
    }
    Console.WriteLine("[2/5] Cancellation observed by async rule.");
    MSTestAssertions.That(() => canceled.Should().BeTrue());

    // 3) Valid command executes once.
    CreateOrderHandler.Executions = 0;
    var created = await broker.DispatchAsync<CreateOrderCommand, string>(
        new CreateOrderCommand("unique-user", "user@example.com", 1, new AddressDto("Main", "Geleen"), [new OrderLineDto("SKU-1", 1)]),
        default).ConfigureAwait(false);
    Console.WriteLine($"[3/5] Valid command executed: {created}");
    MSTestAssertions.That(() => created.Should().Be("created:unique-user"));
    MSTestAssertions.That(() => CreateOrderHandler.Executions.Should().Be(1));

    // 4) Localization: same validation, different culture message.
    var previousCulture = CultureInfo.CurrentUICulture;
    try {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        var en = await CaptureMessageAsync(broker).ConfigureAwait(false);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var ar = await CaptureMessageAsync(broker).ConfigureAwait(false);
        Console.WriteLine($"[4/5] Localized messages: en='{en}' ar='{ar}'");
        MSTestAssertions.That(() => en.Should().NotBe(ar));
    }
    finally {
        CultureInfo.CurrentUICulture = previousCulture;
    }

    // 5) HTTP/metadata smoke: ProblemDetails + OpenAPI + JSON Schema + client rules.
    var address = app.Urls.Single();
    using var client = new HttpClient { BaseAddress = new Uri(address) };

    var badResponse = await client.PostAsJsonAsync("/orders", invalid, ShowcaseJsonContext.Default.CreateOrderCommand).ConfigureAwait(false);
    var badBody = await badResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
    Console.WriteLine($"[5/5] HTTP invalid status: {(int)badResponse.StatusCode}");
    MSTestAssertions.That(() => ((int)badResponse.StatusCode).Should().Be(400));
    MSTestAssertions.That(() => badBody.Should().Contain("errors"));

    var openApi = await client.GetStringAsync("/openapi/v1.json").ConfigureAwait(false);
    MSTestAssertions.That(() => openApi.Should().Contain("/orders"));
    MSTestAssertions.That(() => openApi.Should().Contain("CreateOrderCommand"));
    AssertOpenApiConstraints(openApi);

    var schema = await client.GetStringAsync("/schema/create-order").ConfigureAwait(false);
    MSTestAssertions.That(() => schema.Should().Contain("\"required\""));
    MSTestAssertions.That(() => schema.Should().Contain("Customer"));

    var rules = await client.GetStringAsync("/client-rules/create-order").ConfigureAwait(false);
    MSTestAssertions.That(() => rules.Should().Contain("Customer"));

    Console.WriteLine("=== Validation showcase verified ===");
}
finally {
    await app.StopAsync().ConfigureAwait(false);
}

static void AssertOpenApiConstraints(string openApi) {
    using var document = JsonDocument.Parse(openApi);
    var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
    var command = schemas.GetProperty("CreateOrderCommand");
    var properties = command.GetProperty("properties");
    var address = schemas.GetProperty("AddressDto").GetProperty("properties");
    var lineItems = properties.GetProperty("lines").GetProperty("items").GetProperty("properties");

    var required = command.GetProperty("required").EnumerateArray()
        .Select(static item => item.GetString())
        .ToArray();

    foreach(var name in new[] { "customer", "email", "quantity", "address", "lines" }) {
        MSTestAssertions.That(() => required.Should().Contain(name));
    }
    MSTestAssertions.That(() => properties.GetProperty("customer").GetProperty("minLength").GetInt32().Should().Be(1));
    MSTestAssertions.That(() => properties.GetProperty("email").GetProperty("format").GetString().Should().Be("email"));
    MSTestAssertions.That(() => properties.GetProperty("quantity").GetProperty("exclusiveMinimum").GetDecimal().Should().Be(0m));
    MSTestAssertions.That(() => properties.GetProperty("lines").GetProperty("minItems").GetInt32().Should().Be(1));
    MSTestAssertions.That(() => address.GetProperty("street").GetProperty("minLength").GetInt32().Should().Be(1));
    MSTestAssertions.That(() => lineItems.GetProperty("sku").GetProperty("minLength").GetInt32().Should().Be(1));
    MSTestAssertions.That(() => lineItems.GetProperty("quantity").GetProperty("exclusiveMinimum").GetDecimal().Should().Be(0m));
}

static async Task<string> CaptureMessageAsync(ICqrsBroker broker) {
    try {
        await broker.DispatchAsync<CreateOrderCommand, string>(
            new CreateOrderCommand("", "user@example.com", 1, new AddressDto("Main", "Geleen"), [new OrderLineDto("SKU-1", 1)]),
            default).ConfigureAwait(false);
        return "";
    }
    catch(ValidationException ex) {
        return ex.Errors[0].Message ?? ex.Errors[0].MessageId.Id;
    }
}

namespace Jeninnet.CQRS.Sample.ValidationShowcase {
    public sealed record AddressDto(string Street, string City);
    public sealed record OrderLineDto(string Sku, int Quantity);
    public sealed record CreateOrderCommand(string Customer, string Email, int Quantity, AddressDto Address, IReadOnlyList<OrderLineDto> Lines) : ICommand<string>;

    public interface IUserNameStore {
        ValueTask<bool> ExistsAsync(string name, CancellationToken cancellationToken);
    }

    public sealed class InMemoryUserNameStore : IUserNameStore {
        public ValueTask<bool> ExistsAsync(string name, CancellationToken cancellationToken) => ValueTask.FromResult(false);
    }

    public sealed class CreateOrderCommandValidator : IValidator<CreateOrderCommand>, ISyncValidator<CreateOrderCommand>, IAsyncValidator<CreateOrderCommand>, IValidationDescriptorProvider {
        private static readonly IValidationDescriptor _descriptor = new CreateOrderCommandDescriptorProvider().Describe();
        private readonly IUserNameStore _store;

        public CreateOrderCommandValidator(IUserNameStore store) => _store = store;

        public IValidationDescriptor Describe() => _descriptor;

        public ValidationResult Validate(CreateOrderCommand request) => ValidateCore(request);
        public ValidationResult Validate(CreateOrderCommand request, IEnumerable<string>? ruleSets) => Validate(request);

        public async ValueTask<ValidationResult> ValidateAsync(CreateOrderCommand request, CancellationToken cancellationToken = default) {
            var core = ValidateCore(request);
            var errors = new List<ValidationError>();
            if(!core.IsValid) {
                errors.AddRange(core.Errors);
            }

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

            if(string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@', StringComparison.Ordinal)) {
                errors.Add(new ValidationError("Email", "A valid email is required.", "EMAIL_INVALID"));
            }

            if(request.Quantity <= 0) {
                errors.Add(new ValidationError("Quantity", "Quantity must be greater than zero.", "QTY_INVALID"));
            }

            if(string.IsNullOrWhiteSpace(request.Address?.Street)) {
                errors.Add(new ValidationError("Address.Street", "Street is required.", "STREET_REQUIRED"));
            }

            if(request.Lines is null || request.Lines.Count == 0) {
                errors.Add(new ValidationError("Lines", "At least one line is required.", "LINES_REQUIRED"));
            } else {
                for(var i = 0; i < request.Lines.Count; i++) {
                    if(string.IsNullOrWhiteSpace(request.Lines[i].Sku)) {
                        errors.Add(new ValidationError($"Lines[{i}].Sku", "SKU is required.", "SKU_REQUIRED"));
                    }

                    if(request.Lines[i].Quantity <= 0) {
                        errors.Add(new ValidationError($"Lines[{i}].Quantity", "Line quantity must be greater than zero.", "LINE_QTY_INVALID"));
                    }
                }
            }

            return errors.Count == 0 ? ValidationResult.Success : ToResult(errors);
        }

        private static ValidationResult ToResult(List<ValidationError> errors) {
            var collector = new ValidationErrorCollector();
            collector.AddRange(errors);

            return ValidationResult.FromErrors(collector);
        }
    }

    public sealed class CreateOrderCommandDescriptorProvider : IValidationDescriptorProvider {
        private static readonly IValidationDescriptor _address = new ValidationDescriptor(
            $"{nameof(CreateOrderCommandValidator)}.Address",
            [new ValidationMemberDescriptor("Street", [new ValidationRuleDescriptor("NotEmpty", errorCode: "STREET_REQUIRED")], typeof(string))],
            typeof(AddressDto));

        private static readonly IValidationDescriptor _line = new ValidationDescriptor(
            $"{nameof(CreateOrderCommandValidator)}.Lines",
            [
                new ValidationMemberDescriptor("Sku", [new ValidationRuleDescriptor("NotEmpty", errorCode: "SKU_REQUIRED")], typeof(string)),
                new ValidationMemberDescriptor("Quantity", [new ValidationRuleDescriptor("GreaterThan", parameters: new Dictionary<string, object?> { ["Threshold"] = 0 }, errorCode: "LINE_QTY_INVALID")], typeof(int))
            ],
            typeof(OrderLineDto));

        public IValidationDescriptor Describe() => new ValidationDescriptor(
            nameof(CreateOrderCommandValidator),
            [
                new ValidationMemberDescriptor("Customer", [new ValidationRuleDescriptor("NotEmpty", errorCode: "CUSTOMER_REQUIRED")], typeof(string)),
                new ValidationMemberDescriptor("Email", [new ValidationRuleDescriptor("Email", errorCode: "EMAIL_INVALID")], typeof(string)),
                new ValidationMemberDescriptor("Quantity", [new ValidationRuleDescriptor("GreaterThan", parameters: new Dictionary<string, object?> { ["Threshold"] = 0 }, errorCode: "QTY_INVALID")], typeof(int)),
                new ValidationMemberDescriptor("Address", [new ValidationRuleDescriptor("Nested", nestedDescriptor: _address)], typeof(AddressDto)),
                new ValidationMemberDescriptor("Lines", [
                    new ValidationRuleDescriptor("NotEmpty", errorCode: "LINES_REQUIRED"),
                    new ValidationRuleDescriptor("ForEach", nestedDescriptor: _line)
                ], typeof(IReadOnlyList<OrderLineDto>))
            ],
            typeof(CreateOrderCommand));
    }

    public sealed class CreateOrderHandler : ICommandHandler<CreateOrderCommand, string> {
        public static int Executions { get; set; }

        public Task<string> HandleAsync(CreateOrderCommand command, CancellationToken cancellationToken) {
            Executions++;
            return Task.FromResult($"created:{command.Customer}");
        }
    }

    public sealed record OrderCreatedPayload(string Id);
    public sealed record ErrorPayload(string Title);
    public sealed record ValidationProblemPayload(string Type, string Title, int Status, IDictionary<string, string[]> Errors);

    [JsonSerializable(typeof(CreateOrderCommand))]
    [JsonSerializable(typeof(AddressDto))]
    [JsonSerializable(typeof(OrderLineDto))]
    [JsonSerializable(typeof(OrderLineDto[]))]
    [JsonSerializable(typeof(OrderCreatedPayload))]
    [JsonSerializable(typeof(ErrorPayload))]
    [JsonSerializable(typeof(ValidationProblemPayload))]
    [JsonSerializable(typeof(Dictionary<string, string[]>))]
    internal sealed partial class ShowcaseJsonContext : JsonSerializerContext;
}
