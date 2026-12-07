//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Encryption;

/// <summary>
/// Options for <c>AddCqrsPayloadEncryption</c>.
/// </summary>
public sealed class CqrsEncryptionOptions {
    /// <summary>
    /// Gets or sets the key provider. Required; the package ships no built-in keys and never
    /// switches encryption on by default.
    /// </summary>
    public IEncryptionKeyProvider? KeyProvider { get; set; }
}
