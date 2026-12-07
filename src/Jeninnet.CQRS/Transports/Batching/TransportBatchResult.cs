//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transports;

/// <summary>
/// The per-message outcome of one batch delivery. There is exactly one item per delivered
/// envelope, ordered by <see cref="TransportBatchItemResult.Index"/>.
/// </summary>
/// <remarks>
/// Returning a result for every envelope is the acknowledgement contract: the transport must not
/// infer success from a handler return value or replay successful items because one sibling
/// failed. Use the factory methods rather than constructing a result directly so the contiguous
/// index rule is enforced.
/// </remarks>
public sealed class TransportBatchResult {
    private TransportBatchResult(TransportBatchItemResult[] items, bool fullySuccessful, int? firstFailedIndex) {
        Items = items;
        IsFullySuccessful = fullySuccessful;
        FirstFailedIndex = firstFailedIndex;
    }

    /// <summary>Gets the ordered per-envelope results.</summary>
    public IReadOnlyList<TransportBatchItemResult> Items { get; }

    /// <summary>Gets a value indicating whether every item succeeded.</summary>
    public bool IsFullySuccessful { get; }

    /// <summary>Gets the lowest failed index, or <see langword="null"/> when every item succeeded.</summary>
    public int? FirstFailedIndex { get; }

    /// <summary>
    /// Creates a result from per-envelope outcomes. The indexes must be contiguous starting at
    /// zero; the items are reordered by index before they are exposed.
    /// </summary>
    /// <param name="items">One outcome per delivered envelope.</param>
    /// <returns>The validated result.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="items"/> is empty, contains a gap, or repeats an index.
    /// </exception>
    public static TransportBatchResult Create(IEnumerable<TransportBatchItemResult> items) {
        Guard.NotNull(items);
        var ordered = items.ToArray();

        if(ordered.Length is 0) {
            throw new ArgumentException("A batch result must contain at least one item.", nameof(items));
        }

        Array.Sort(ordered, static (left, right) => left.Index.CompareTo(right.Index));
        int? firstFailedIndex = null;

        for(var index = 0; index < ordered.Length; index++) {
            if(ordered[index].Index != index) {
                throw new ArgumentException(
                    $"Batch result indexes must be contiguous starting at zero; expected {index} but found {ordered[index].Index}.",
                    nameof(items));
            }

            if(!ordered[index].Succeeded) {
                firstFailedIndex ??= index;
            }
        }

        return new TransportBatchResult(ordered, firstFailedIndex is null, firstFailedIndex);
    }

    /// <summary>Creates a result in which every item succeeded.</summary>
    /// <param name="count">The number of delivered envelopes; at least one.</param>
    /// <returns>The successful result.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than one.</exception>
    public static TransportBatchResult AllSucceeded(int count) =>
        Create(SuccessItems(count));

    /// <summary>Creates a result in which every item failed with the same error.</summary>
    /// <param name="count">The number of delivered envelopes; at least one.</param>
    /// <param name="error">The failure that applies to every item.</param>
    /// <returns>The failed result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="error"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is less than one.</exception>
    public static TransportBatchResult AllFailed(int count, Exception error) {
        Guard.NotNull(error);

        return Create(FailedItems(count, error));
    }

    /// <summary>Creates a result with one failed item and the remaining items successful.</summary>
    /// <param name="count">The number of delivered envelopes; at least one.</param>
    /// <param name="failedIndex">The zero-based position of the failed item.</param>
    /// <param name="error">The failure for that item, or <see langword="null"/>.</param>
    /// <returns>The mixed result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="count"/> is less than one or <paramref name="failedIndex"/> is outside the batch.
    /// </exception>
    public static TransportBatchResult FailedAt(int count, int failedIndex, Exception? error = null) {
        if(failedIndex < 0 || failedIndex >= count) {
            throw new ArgumentOutOfRangeException(
                nameof(failedIndex),
                failedIndex,
                "The failed index must be inside the delivered batch.");
        }

        var items = SuccessItems(count);
        items[failedIndex] = TransportBatchItemResult.Failure(failedIndex, error);

        return Create(items);
    }

    private static TransportBatchItemResult[] SuccessItems(int count) {
        if(count < 1) {
            throw new ArgumentOutOfRangeException(nameof(count), count, "A batch result requires at least one item.");
        }

        var items = new TransportBatchItemResult[count];

        for(var index = 0; index < count; index++) {
            items[index] = TransportBatchItemResult.Success(index);
        }

        return items;
    }

    private static TransportBatchItemResult[] FailedItems(int count, Exception error) {
        if(count < 1) {
            throw new ArgumentOutOfRangeException(nameof(count), count, "A batch result requires at least one item.");
        }

        var items = new TransportBatchItemResult[count];

        for(var index = 0; index < count; index++) {
            items[index] = TransportBatchItemResult.Failure(index, error);
        }

        return items;
    }
}
