//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Resilience;

/// <summary>Composes the tenant-qualified key shared by the resilience behaviors.</summary>
internal static class BehaviorKey {
    internal static string Compose<TRequest>(Func<object, string>? selector, ITenantScopedKey? tenantKeys, TRequest request) {
        var key = selector is null ? typeof(TRequest).FullName ?? typeof(TRequest).Name : selector(request!);

        return tenantKeys?.Compose(key) ?? key;
    }
}
