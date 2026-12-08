//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore;

internal sealed class DurabilitySchemaStartupHostedService(
    IdempotencySchemaManager schemaManager,
    IOptions<DurabilitySchemaOptions> options) : Microsoft.Extensions.Hosting.IHostedService {
    public async Task StartAsync(CancellationToken cancellationToken) {
        var value = options.Value;
        if(value.AutoMigrateOnStartup) {
            await schemaManager.MigrateAsync(value, cancellationToken).ConfigureAwait(false);
        }

        if(value.ValidateSchemaOnStartup || value.AutoMigrateOnStartup) {
            await schemaManager.ValidateAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
