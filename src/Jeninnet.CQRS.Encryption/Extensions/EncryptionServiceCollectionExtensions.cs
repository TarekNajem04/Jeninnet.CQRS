//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption.Extensions;

/// <summary>
/// Registration helpers for opt-in payload encryption.
/// </summary>
public static class EncryptionServiceCollectionExtensions {
    /// <summary>
    /// Replaces the default <see cref="IMessageSerializer"/> with an AES-GCM encrypting wrapper.
    /// Call this after registering a custom serializer; the wrapper keeps that serializer as the
    /// plaintext format.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Configures the key provider.</param>
    /// <returns>The updated service collection.</returns>
    /// <exception cref="InvalidOperationException">The method was called more than once or no key provider was configured.</exception>
    public static IServiceCollection AddCqrsPayloadEncryption(
        this IServiceCollection services,
        Action<CqrsEncryptionOptions> configure) {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        if(services.Any(static descriptor => descriptor.ServiceType == typeof(EncryptionRegistrationMarker))) {
            throw new InvalidOperationException(
                "AddCqrsPayloadEncryption must be called once. Register a custom serializer before it.");
        }

        services.AddSingleton<EncryptionRegistrationMarker>();
        services.AddOptions<CqrsEncryptionOptions>().Configure(configure);

        // Ensure the default serializer exists before it is wrapped. A custom serializer
        // registered earlier wins through TryAdd and is the one captured below.
        services.AddCqrsMessageSerialization();

        var innerDescriptor = services.LastOrDefault(
            static descriptor => descriptor.ServiceType == typeof(IMessageSerializer));

        if(innerDescriptor is null) {
            throw new InvalidOperationException(
                "No IMessageSerializer is registered. Register one before adding payload encryption.");
        }

        services.RemoveAll<IMessageSerializer>();
        services.AddSingleton<IMessageSerializer>(provider => {
            var options = provider.GetRequiredService<IOptions<CqrsEncryptionOptions>>().Value;
            var keys = options.KeyProvider
                ?? throw new InvalidOperationException(
                    "Set CqrsEncryptionOptions.KeyProvider before resolving IMessageSerializer.");

            return new EncryptedMessageSerializer(
                CreateSerializer(provider, innerDescriptor),
                keys);
        });

        return services;
    }

    /// <summary>
    /// Replaces the default serializer with an AES-GCM encrypting wrapper using
    /// <paramref name="keyProvider"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="keyProvider">The key provider.</param>
    /// <returns>The updated service collection.</returns>
    public static IServiceCollection AddCqrsPayloadEncryption(
        this IServiceCollection services,
        IEncryptionKeyProvider keyProvider) {
        ArgumentNullException.ThrowIfNull(keyProvider);

        return services.AddCqrsPayloadEncryption(options => options.KeyProvider = keyProvider);
    }

    private static IMessageSerializer CreateSerializer(IServiceProvider provider, ServiceDescriptor descriptor) {
        if(descriptor.ImplementationInstance is IMessageSerializer instance) {
            return instance;
        }

        if(descriptor.ImplementationFactory is { } factory) {
            return factory(provider) as IMessageSerializer
                ?? throw new InvalidOperationException("The registered serializer factory did not return an IMessageSerializer.");
        }

        if(descriptor.ImplementationType is { } implementationType) {
            return ActivatorUtilities.CreateInstance(provider, implementationType) as IMessageSerializer
                ?? throw new InvalidOperationException("The registered serializer type is not an IMessageSerializer.");
        }

        throw new InvalidOperationException("The registered IMessageSerializer descriptor has no implementation.");
    }

    private sealed class EncryptionRegistrationMarker; // NOSONAR: Empty marker type used only to make registration idempotent.
}
