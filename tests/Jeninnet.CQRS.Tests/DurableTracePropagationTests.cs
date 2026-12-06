//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Tests;

/// <summary>
/// Verifies that a durable deferred envelope restores its stored producer context before the
/// command pipeline runs, so a restart or pump pass keeps the original trace.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class DurableTracePropagationTests {
    [TestMethod]
    public async Task DeferredDispatch_RestoresTheStoredRemoteParentAsync() {
        // Arrange
        using var listener = new ActivityListener {
            ShouldListenTo = source => string.Equals(source.Name, CqrsDiagnosticNames.SOURCE_NAME, StringComparison.Ordinal),
            Sample = static (ref _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);

        var dispatcher = new RecordingCommandDispatcher();
        var services = new ServiceCollection();
        services.AddSingleton<ICommandDispatcher>(dispatcher);
        services.AddSingleton<IQueryDispatcher>(new NoQueryDispatcher());
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        services.AddCqrsDiagnostics();
        await using var provider = services.BuildServiceProvider();

        using var producer = CqrsDiagnostics.ActivitySource.StartActivity("Producer", ActivityKind.Producer)!;
        var traceContext = TransportTraceContext.Capture();
        var envelope = new DeferredEnvelope<TraceCommand>(new TraceCommand("deferred"), DateTimeOffset.UtcNow, null) {
            TraceContext = traceContext,
        };

        // Act
        await envelope.DispatchAsync(provider, CancellationToken.None).ConfigureAwait(false);

        // Assert
        var current = dispatcher.Current;
        MSTestAssertions.That(() => traceContext.Should().NotBeNull());
        MSTestAssertions.That(() => current.Should().NotBeNull());
        var activity = current!;
        MSTestAssertions.That(() => activity.OperationName.Should().Be(CqrsDiagnosticNames.CONSUME_ACTIVITY));
        MSTestAssertions.That(() => activity.TraceId.Should().Be(producer.TraceId));
        MSTestAssertions.That(() => activity.ParentSpanId.Should().Be(producer.SpanId));
    }

    private sealed record TraceCommand(string Value) : ICommand;

    private sealed class RecordingCommandDispatcher : ICommandDispatcher {
        internal Activity? Current { get; private set; }

        public Task<TResult> DispatchAsync<TCommand, TResult>(TCommand command, CancellationToken cancellationToken = default)
            where TCommand : ICommand<TResult> =>
            throw new NotSupportedException();

        public Task DispatchAsync<TCommand>(TCommand command, CancellationToken cancellationToken = default)
            where TCommand : ICommand {
            Current = Activity.Current;

            return Task.CompletedTask;
        }
    }

    private sealed class NoQueryDispatcher : IQueryDispatcher {
        public Task<TResult> DispatchAsync<TQuery, TResult>(TQuery query, CancellationToken cancellationToken = default)
            where TQuery : IQuery<TResult> =>
            throw new NotSupportedException();

        public IAsyncEnumerable<TItem> StreamAsync<TQuery, TItem>(TQuery query, CancellationToken cancellationToken = default)
            where TQuery : IStreamQuery<TItem> =>
            throw new NotSupportedException();
    }
}
