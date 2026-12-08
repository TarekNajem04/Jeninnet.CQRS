//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Validation.Tests;

[TestClass]
public class ValidationBehaviorContractTests {
    public sealed record Cmd(string Name) : ICommand<string>;

    private static ValidationResult Fail(string member, string message) {
        ValidationErrorCollector collector = [];
        collector.Add(new ValidationError(member, message));
        return ValidationResult.FromErrors(collector);
    }

    private sealed class FullSyncValidator : IValidator<Cmd> {
        public int Calls;
        public ValidationResult Validate(Cmd request) { Calls++; return string.IsNullOrWhiteSpace(request.Name) ? Fail("Name", "required") : ValidationResult.Success; }
        public ValidationResult Validate(Cmd request, IEnumerable<string>? ruleSets) => Validate(request);
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, CancellationToken cancellationToken = default) { Calls++; return ValueTask.FromResult(string.IsNullOrWhiteSpace(request.Name) ? Fail("Name", "required") : ValidationResult.Success); }
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default) => ValidateAsync(request, cancellationToken);
    }

    private sealed class FullAsyncOnlyValidator : IValidator<Cmd> {
        public int Calls;
        public ValidationResult Validate(Cmd request) => throw new AsyncValidatorInvokedSynchronouslyException("async-only");
        public ValidationResult Validate(Cmd request, IEnumerable<string>? ruleSets) => Validate(request);
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, CancellationToken cancellationToken = default) { Calls++; return ValueTask.FromResult(string.IsNullOrWhiteSpace(request.Name) ? Fail("Name", "async-required") : ValidationResult.Success); }
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default) => ValidateAsync(request, cancellationToken);
    }

    private sealed class SyncOnlyValidator : ISyncValidator<Cmd> {
        public int Calls;
        public ValidationResult Validate(Cmd request) { Calls++; return string.IsNullOrWhiteSpace(request.Name) ? Fail("Name", "sync-only") : ValidationResult.Success; }
        public ValidationResult Validate(Cmd request, IEnumerable<string>? ruleSets) => Validate(request);
    }

    private sealed class AsyncOnlyValidator : IAsyncValidator<Cmd> {
        public int Calls;
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, CancellationToken cancellationToken = default) { Calls++; return ValueTask.FromResult(string.IsNullOrWhiteSpace(request.Name) ? Fail("Name", "async-only") : ValidationResult.Success); }
        public ValueTask<ValidationResult> ValidateAsync(Cmd request, IEnumerable<string>? ruleSets, CancellationToken cancellationToken = default) => ValidateAsync(request, cancellationToken);
    }

    private static ValidationBehavior<Cmd, string> Behavior(IEnumerable<IValidator<Cmd>> full, IEnumerable<ISyncValidator<Cmd>> sync, IEnumerable<IAsyncValidator<Cmd>> async) =>
        new(full, sync, async, NullLogger<ValidationBehavior<Cmd, string>>.Instance);

    private static readonly Func<Cmd, CancellationToken, Task<string>> _next = static (_, _) => Task.FromResult("ok");

    private static async Task<ValidationException> CaptureAsync(Func<Task> action) {
        ValidationException? captured = null;
        Func<Task> wrapped = async () => {
            try { await action().ConfigureAwait(false); }
            catch(ValidationException ex) { captured = ex; throw; }
        };
        await MSTestAssertions.ThatAsync(() => wrapped.Should().ThrowExactlyAsync<ValidationException>());
        return captured!;
    }

    [TestMethod]
    public async Task Full_validator_registered_as_all_contracts_runs_once() {
        var v = new FullSyncValidator();
        var behavior = Behavior([v], [v], [v]);
        var ex = await CaptureAsync(async () => await behavior.HandleAsync(new Cmd(""), (c, ct) => _next(c, ct), TestContext.CancellationToken));
        MSTestAssertions.That(() => v.Calls.Should().Be(1));
        MSTestAssertions.That(() => ex.Errors.Count.Should().Be(1));
        MSTestAssertions.That(() => ex.Errors[0].MemberName.Should().Be("Name"));
        MSTestAssertions.That(() => ex.Errors[0].Message.Should().Be("required"));
    }

    [TestMethod]
    public async Task Async_only_full_validator_does_not_throw_sync_and_runs_once() {
        var v = new FullAsyncOnlyValidator();
        var behavior = Behavior([v], [v], [v]);
        var ex = await CaptureAsync(async () => await behavior.HandleAsync(new Cmd(""), (c, ct) => _next(c, ct), TestContext.CancellationToken));
        MSTestAssertions.That(() => v.Calls.Should().Be(1));
        MSTestAssertions.That(() => ex.Errors.Count.Should().Be(1));
    }

    [TestMethod]
    public async Task Full_validator_registered_only_as_IValidator_is_discovered() {
        var v = new FullSyncValidator();
        var behavior = Behavior([v], [], []);
        var ex = await CaptureAsync(async () => await behavior.HandleAsync(new Cmd(""), (c, ct) => _next(c, ct), TestContext.CancellationToken));
        MSTestAssertions.That(() => v.Calls.Should().Be(1));
        MSTestAssertions.That(() => ex.Errors.Count.Should().Be(1));
    }

    [TestMethod]
    public async Task Legacy_sync_only_and_async_only_validators_still_work() {
        var sync = new SyncOnlyValidator();
        var asyncv = new AsyncOnlyValidator();
        var behavior = Behavior([], [sync], [asyncv]);
        var ex = await CaptureAsync(async () => await behavior.HandleAsync(new Cmd(""), (c, ct) => _next(c, ct), TestContext.CancellationToken));
        MSTestAssertions.That(() => sync.Calls.Should().Be(1));
        MSTestAssertions.That(() => asyncv.Calls.Should().Be(1));
        MSTestAssertions.That(() => ex.Errors.Count.Should().Be(2));
    }

    public TestContext TestContext { get; set; } = null!;
}
