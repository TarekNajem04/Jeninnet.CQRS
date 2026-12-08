//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Validation.Tests;

[TestClass]
public class ValidationBehaviorCancellationTests {
    public sealed record Cmd(string Name) : ICommand<string>;

    private sealed class CancelAwareAsyncValidator : IAsyncValidator<Cmd> {
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, CancellationToken cancellationToken = default) {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(ValidationResult.Success);
        }
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default) => ValidateAsync(request, cancellationToken);
    }

    private sealed class CancelAwareFullValidator : IValidator<Cmd> {
        public ValidationResult Validate(Cmd request) => ValidationResult.Success;
        public ValidationResult Validate(Cmd request, IEnumerable<string>? ruleSets) => ValidationResult.Success;
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, CancellationToken cancellationToken = default) {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(ValidationResult.Success);
        }
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default) => ValidateAsync(request, cancellationToken);
    }

    [TestMethod]
    public async Task Cancellation_propagates_for_legacy_async_validator() {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var behavior = new ValidationBehavior<Cmd, string>([], [], [new CancelAwareAsyncValidator()], NullLogger<ValidationBehavior<Cmd, string>>.Instance);
        Func<Task> action = async () => await behavior.HandleAsync(new Cmd("x"), static (_, _) => Task.FromResult("ok"), cts.Token);
        await MSTestAssertions.ThatAsync(() => action.Should().ThrowExactlyAsync<OperationCanceledException>());
    }

    [TestMethod]
    public async Task Cancellation_propagates_for_full_validator() {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var behavior = new ValidationBehavior<Cmd, string>([new CancelAwareFullValidator()], [], [], NullLogger<ValidationBehavior<Cmd, string>>.Instance);
        Func<Task> action = async () => await behavior.HandleAsync(new Cmd("x"), static (_, _) => Task.FromResult("ok"), cts.Token);
        await MSTestAssertions.ThatAsync(() => action.Should().ThrowExactlyAsync<OperationCanceledException>());
    }
}
