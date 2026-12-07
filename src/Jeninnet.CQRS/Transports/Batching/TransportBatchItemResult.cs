//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// The outcome a batch consumer reports for one envelope in a <see cref="TransportBatch"/>.
/// </summary>
/// <remarks>
/// A result is either successful or failed. A successful item is acknowledged and must not be
/// replayed; a failed item may be retried or dead-lettered by the transport. The error is carried
/// for logging and dead-letter records but is not required: a handler may report a failure
/// without an exception when the transport only needs the retry decision.
/// </remarks>
public readonly record struct TransportBatchItemResult {
    private TransportBatchItemResult(int index, bool succeeded, Exception? error) {
        Index = index;
        Succeeded = succeeded;
        Error = error;
    }

    /// <summary>Gets the zero-based position of the item in the delivered batch.</summary>
    public int Index { get; }

    /// <summary>Gets a value indicating whether the item was handled successfully.</summary>
    public bool Succeeded { get; }

    /// <summary>Gets the failure that explains an unsuccessful item, when the handler supplied one.</summary>
    public Exception? Error { get; }

    /// <summary>Creates a successful item result.</summary>
    /// <param name="index">The zero-based position in the batch.</param>
    /// <returns>The successful result.</returns>
    public static TransportBatchItemResult Success(int index) =>
        new(index, succeeded: true, error: null);

    /// <summary>Creates a failed item result.</summary>
    /// <param name="index">The zero-based position in the batch.</param>
    /// <param name="error">The failure, or <see langword="null"/> when the handler has no exception to share.</param>
    /// <returns>The failed result.</returns>
    public static TransportBatchItemResult Failure(int index, Exception? error = null) =>
        new(index, succeeded: false, error: error);
}
