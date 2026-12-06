//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sample.Migration;

public sealed class TimingBehavior<TRequest, TResponse>(
    ILogger<TimingBehavior<TRequest, TResponse>> logger) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull {
    private static readonly Action<ILogger, string, TimeSpan, Exception?> _handled =
        LoggerMessage.Define<string, TimeSpan>(
            LogLevel.Information,
            new EventId(0, "MigrationTiming"),
            "Handled {Request} in {Elapsed}.");

    public async Task<TResponse> HandleAsync(
        TRequest request,
        Func<TRequest, CancellationToken, Task<TResponse>> next,
        CancellationToken cancellationToken) {
        var started = TimeProvider.System.GetTimestamp();
        var response = await next(request, cancellationToken).ConfigureAwait(false);
        _handled(logger, typeof(TRequest).Name, TimeProvider.System.GetElapsedTime(started), null);

        return response;
    }
}
