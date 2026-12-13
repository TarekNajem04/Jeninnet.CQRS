//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.ValidationShowcase.Tests;

/// <summary>
/// Certifies the real ASP.NET Core OpenAPI document, not a hand-built schema:
/// <see cref="Microsoft.AspNetCore.OpenApi"/> runs the Validation transformer against the
/// registered descriptor and must project the per-member constraints into the command schema.
/// </summary>
[TestClass]
public sealed class OpenApiConstraintParityTests {
    /// <summary>The MSTest context.</summary>
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task GeneratedDocument_ProjectsPerMemberConstraintsAsync() {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSchemaConstraintsFromValidators(new CreateOrderCommandDescriptorProvider());
        builder.Services.AddOpenApi(options => options.AddSchemaConstraintsFromValidators());

        await using var app = builder.Build();
        app.MapOpenApi();
        app.MapPost("/orders", static (CreateOrderCommand command) => Results.Ok(command));

        await app.StartAsync(TestContext.CancellationToken).ConfigureAwait(false);

        try {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            var json = await client.GetStringAsync("/openapi/v1.json", TestContext.CancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(json);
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
        finally {
            await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }
}
