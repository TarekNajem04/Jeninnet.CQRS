//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Administration;
using Microsoft.Extensions.DependencyInjection;

namespace Jeninnet.CQRS.Idempotency.EntityFrameworkCore.Administration;

internal static class AdminStoreSupport {
    internal static string SimplifyTypeName(string typeName) {
        if(string.IsNullOrWhiteSpace(typeName)) {
            return string.Empty;
        }

        var comma = typeName.IndexOf(',');
        var simple = comma >= 0 ? typeName[..comma] : typeName;
        var dot = simple.LastIndexOf('.');

        return dot >= 0 ? simple[(dot + 1)..] : simple;
    }

    internal static int ClampLimit(int limit) => Math.Clamp(limit, 1, 1000);

    internal static int ClampOffset(int offset) => Math.Max(offset, 0);

    internal static async Task WriteAuditAsync(
        IServiceProvider services,
        AdminAuditRecord record,
        CancellationToken cancellationToken) {
        var sink = services.GetService<IAdminAuditSink>();
        if(sink is null) {
            return;
        }

        try {
            await sink.WriteAsync(record, cancellationToken).ConfigureAwait(false);
        }
        catch {
            // Audit must never mask the operation result.
        }
    }
}
