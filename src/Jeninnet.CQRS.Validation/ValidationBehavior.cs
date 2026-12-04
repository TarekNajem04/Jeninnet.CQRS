//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Validation;

/// <summary>
/// Represents a CQRS pipeline behavior that executes all registered validators
/// for the request type before invoking the next behavior or handler in the pipeline.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The response type.</typeparam>
public sealed class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> {
    private readonly IValidator<TRequest>[] _fullValidators;
    private readonly ISyncValidator<TRequest>[] _syncValidators;
    private readonly IAsyncValidator<TRequest>[] _asyncValidators;
    private readonly ILogger<ValidationBehavior<TRequest, TResponse>> _logger;
    private readonly CqrsValidationOptions? _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationBehavior{TRequest, TResponse}"/> class.
    /// </summary>
    public ValidationBehavior(
        IEnumerable<ISyncValidator<TRequest>> syncValidators,
        IEnumerable<IAsyncValidator<TRequest>> asyncValidators,
        ILogger<ValidationBehavior<TRequest, TResponse>> logger,
        IOptions<CqrsValidationOptions>? options = null)
        : this([], syncValidators, asyncValidators, logger, options) { }

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationBehavior{TRequest, TResponse}"/> class.
    /// </summary>
    public ValidationBehavior(
        IEnumerable<IValidator<TRequest>> validators,
        IEnumerable<ISyncValidator<TRequest>> syncValidators,
        IEnumerable<IAsyncValidator<TRequest>> asyncValidators,
        ILogger<ValidationBehavior<TRequest, TResponse>> logger,
        IOptions<CqrsValidationOptions>? options = null) {
        _logger = logger;
        _options = options?.Value;

        var full = (validators ?? []).Where(static v => v is not null).ToArray();
        var fullTypes = new HashSet<Type>(full.Select(static v => v.GetType()));

        _fullValidators = full;
        _syncValidators = (syncValidators ?? [])
            .Where(v => v is not null && v is not IValidator<TRequest> && !fullTypes.Contains(v.GetType()))
            .ToArray();
        _asyncValidators = (asyncValidators ?? [])
            .Where(v => v is not null && v is not IValidator<TRequest> && !fullTypes.Contains(v.GetType()))
            .ToArray();

        _handleStartLoggerMessage = logger is null ? null : LoggerMessage.Define<string, int, int, int>(LogLevel.Debug, new EventId(1, EVENT_NAME), "Starting validation for request type {RequestType}. Unique validators: {UniqueCount} (sync: {SyncCount}, async: {AsyncCount}).");
        _handleEndLoggerMessage = logger is null ? null : LoggerMessage.Define<string>(LogLevel.Debug, new EventId(1, EVENT_NAME), "Validation succeeded for request type {RequestType}.");
        _warningLoggerMessage = logger is null ? null : LoggerMessage.Define<string, int>(LogLevel.Warning, new EventId(2, EVENT_NAME), "Validation failed for request type {RequestType} with {ErrorCount} error(s).");
        _warningLoggerMessage10 = logger is null ? null : LoggerMessage.Define<string, string, ValidationErrorSeverity>(LogLevel.Warning, new EventId(2, EVENT_NAME), "Validation error on member '{Member}': {Message} (Severity: {Severity}).");
        _warningLoggerMessageGreaterThan10 = logger is null ? null : LoggerMessage.Define<int>(LogLevel.Warning, new EventId(2, EVENT_NAME), "Validation produced a large number of errors ({ErrorCount}); detailed logging is suppressed.");
        _warningLoggerMessageRequest = logger is null ? null : LoggerMessage.Define<string, string>(LogLevel.Warning, new EventId(2, EVENT_NAME), "Validation failure occurred for request type {RequestType}. Request instance type: {InstanceType}.");
    }

    #region LoggerMessage
    private const string EVENT_NAME = "ValidationFailed";
    private readonly Action<ILogger, string, int, int, int, Exception?>? _handleStartLoggerMessage;
    private readonly Action<ILogger, string, Exception?>? _handleEndLoggerMessage;
    private readonly Action<ILogger, string, int, Exception?>? _warningLoggerMessage;
    private readonly Action<ILogger, string, string, ValidationErrorSeverity, Exception?>? _warningLoggerMessage10;
    private readonly Action<ILogger, int, Exception?>? _warningLoggerMessageGreaterThan10;
    private readonly Action<ILogger, string, string, Exception?>? _warningLoggerMessageRequest;
    #endregion

    /// <inheritdoc />
    public async Task<TResponse> HandleAsync(
        TRequest request,
        Func<TRequest, CancellationToken, Task<TResponse>> next,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(next);

        if(_fullValidators.Length is 0 && _syncValidators.Length is 0 && _asyncValidators.Length is 0) {
            return await next(request, cancellationToken).ConfigureAwait(false);
        }

        var requestTypeName = typeof(TRequest).FullName ?? typeof(TRequest).Name;
        var asyncCount = _fullValidators.Length + _asyncValidators.Length;
        var uniqueCount = _fullValidators.Length + _syncValidators.Length + _asyncValidators.Length;

        _handleStartLoggerMessage?.Invoke(_logger, requestTypeName, uniqueCount, _syncValidators.Length, asyncCount, null);

        var validationResult = await ValidateRequestAsync(request, cancellationToken).ConfigureAwait(false);

        if(!validationResult.IsValid) {
            LogValidationFailure(request, requestTypeName, validationResult);

            if(_options?.FailureStrategy is CqrsValidationFailureStrategy.Result) {
                var mapper = _options.GetResultMapper(typeof(TResponse))
                    ?? throw new InvalidOperationException(
                        $"No result mapper registered for response type {typeof(TResponse).Name}. " +
                        $"Register one with {nameof(CqrsValidationOptions)}.{nameof(CqrsValidationOptions.UseResultAdapter)}<{typeof(TResponse).Name}>().");

                if(mapper(validationResult) is TResponse response) {
                    return response;
                }

                throw new InvalidOperationException(
                    $"The result mapper for response type {typeof(TResponse).Name} returned no usable response.");
            }

            throw new ValidationException(validationResult.Errors);
        }

        _handleEndLoggerMessage?.Invoke(_logger, requestTypeName, null);
        return await next(request, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ValidationResult> ValidateRequestAsync(TRequest request, CancellationToken cancellationToken) {
        var syncErrors = ExecuteSyncValidators(request);
        var asyncErrors = await ExecuteAsyncValidatorsAsync(request, cancellationToken).ConfigureAwait(false);
        return MergeResults(syncErrors, asyncErrors);
    }

    private static ValidationResult MergeResults(List<ValidationError>? syncErrors, List<ValidationError>? asyncErrors) {
        var hasSync = syncErrors is { Count: > 0 };
        var hasAsync = asyncErrors is { Count: > 0 };
        if(!hasSync && !hasAsync) { return ValidationResult.Success; }

        var collector = new ValidationErrorCollector();
        if(hasSync) { collector.AddRange(syncErrors!); }
        if(hasAsync) { collector.AddRange(asyncErrors!); }
        return ValidationResult.FromErrors(collector);
    }

    private List<ValidationError>? ExecuteSyncValidators(TRequest request) {
        if(_syncValidators.Length is 0) { return null; }
        List<ValidationError>? errors = null;
        foreach(var validator in _syncValidators) {
            var result = validator.Validate(request);
            if(result.IsValid || result.Errors.Count is 0) { continue; }
            errors ??= [];
            errors.AddRange(result.Errors);
        }
        return errors;
    }

    private async Task<List<ValidationError>?> ExecuteAsyncValidatorsAsync(TRequest request, CancellationToken cancellationToken) {
        if(_fullValidators.Length is 0 && _asyncValidators.Length is 0) { return null; }
        List<ValidationError>? errors = null;

        foreach(var validator in _fullValidators) {
            var result = await validator.ValidateAsync(request, cancellationToken).ConfigureAwait(false);
            if(result is { IsValid: true } or { Errors.Count: 0 }) { continue; }
            errors ??= new List<ValidationError>(result.Errors.Count);
            errors.AddRange(result.Errors);
        }

        foreach(var validator in _asyncValidators) {
            var result = await validator.ValidateAsync(request, cancellationToken).ConfigureAwait(false);
            if(result is { IsValid: true } or { Errors.Count: 0 }) { continue; }
            errors ??= new List<ValidationError>(result.Errors.Count);
            errors.AddRange(result.Errors);
        }

        return errors;
    }

    private void LogValidationFailure(TRequest request, string requestTypeName, ValidationResult result) {
        var errorCount = result.Errors.Count;
        _warningLoggerMessage?.Invoke(_logger, requestTypeName, errorCount, null);
        LogValidationErrors(result, errorCount);
        LogRequestInfo(request, requestTypeName);
    }

    private void LogValidationErrors(ValidationResult result, int errorCount) {
        if(errorCount is <= 0) { return; }
        if(errorCount is <= 10 && _warningLoggerMessage10 is not null) {
            foreach(var error in result.Errors) {
                _warningLoggerMessage10(_logger, error.MemberName, error.Message ?? error.MessageId.Id, error.Severity, null);
            }
            return;
        }
        _warningLoggerMessageGreaterThan10?.Invoke(_logger, errorCount, null);
    }

    private void LogRequestInfo(TRequest request, string requestTypeName) {
        if(request is null) { return; }
        var instanceTypeName = request.GetType().FullName ?? request.GetType().Name;
        _warningLoggerMessageRequest?.Invoke(_logger, requestTypeName, instanceTypeName, null);
    }
}
