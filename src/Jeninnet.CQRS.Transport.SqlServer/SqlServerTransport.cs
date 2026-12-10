//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
#pragma warning disable SYSLIB1045 // GeneratedRegex is unavailable on netstandard2.0.

namespace Jeninnet.CQRS.Transport.SqlServer;

/// <summary>
/// SQL Server queue transport. A row is leased with <c>READPAST</c>/<c>UPDLOCK</c>, completed only
/// after the handler succeeds, and dead-lettered after <see cref="SqlServerTransportOptions.MaxDeliveryCount"/>.
/// Delivery is at-least-once; the table is shared by all consumer endpoints in the application.
/// </summary>
public sealed class SqlServerTransport : IMessageTransport, IAsyncDisposable, IDisposable {
    private readonly SqlQueueTransport _inner;

    /// <summary>Initializes the transport from options and the registered consumer handlers.</summary>
    /// <param name="options">Connection, table, polling, and retry options.</param>
    /// <param name="serializer">The payload serializer used to build envelopes.</param>
    /// <param name="handlers">Consumer handlers; each handler owns one queue row set.</param>
    /// <param name="namingConvention">Supplies the default queue prefix.</param>
    /// <param name="deadLetters">Receives poison envelopes after the delivery limit.</param>
    /// <param name="receivePipeline">Applies endpoint filters, retry, and consumption timeout.</param>
    /// <param name="observers">Send, publish, and consume observers.</param>
    /// <param name="faults">Optional test seam that forces completion failures; <see langword="null"/> in production.</param>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S107:Methods should not have too many parameters",
        Justification = "Public DI constructor; the optional services are resolved independently, and an options object would break the constructor contract.")]
    public SqlServerTransport(
        IOptions<SqlServerTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        IDeadLetterStore deadLetters,
        ReceiveFilterPipeline? receivePipeline = null,
        MessageObserverInvoker? observers = null,
        ITransportFaultInjector? faults = null) {
        Guard.NotNull(options);
        Guard.NotNull(namingConvention);

        var value = options.Value;
        Validate(value);

        var settings = new SqlTransportSettings {
            ConnectionFactory = () => new SqlConnection(value.ConnectionString),
            SchemaName = value.SchemaName,
            TableName = value.TableName,
            QueuePrefix = StringCompat.IsNullOrWhiteSpace(value.QueuePrefix) ? namingConvention.Prefix : value.QueuePrefix,
            EnsureSchema = value.EnsureSchema,
            PollInterval = value.PollInterval,
            VisibilityTimeout = value.VisibilityTimeout,
            RetryDelay = value.RetryDelay,
            MaxDeliveryCount = value.MaxDeliveryCount,
            BatchSize = value.BatchSize,
            CommandTimeoutSeconds = value.CommandTimeoutSeconds,
        };

        _inner = new SqlQueueTransport(
            settings,
            SqlServerDialect.Instance,
            serializer,
            handlers,
            namingConvention,
            deadLetters,
            receivePipeline,
            observers,
            faults);
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken = default) => _inner.StartAsync(cancellationToken);

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken = default) => _inner.StopAsync(cancellationToken);

    /// <inheritdoc />
    public Task SendAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) =>
        _inner.SendAsync(message, messageType, options, cancellationToken);

    /// <inheritdoc />
    public Task PublishAsync(object message, Type messageType, TransportMessageOptions? options = null, CancellationToken cancellationToken = default) =>
        _inner.PublishAsync(message, messageType, options, cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _inner.DisposeAsync();

    /// <inheritdoc />
    public void Dispose() => _inner.Dispose();

    private static void Validate(SqlServerTransportOptions options) {
        if(StringCompat.IsNullOrWhiteSpace(options.ConnectionString)) {
            throw new ArgumentException("A SQL Server connection string is required.", nameof(options));
        }

        if(!IsIdentifier(options.SchemaName)) {
            throw new ArgumentException("The schema name must be a simple SQL identifier.", nameof(options));
        }

        if(!IsIdentifier(options.TableName)) {
            throw new ArgumentException("The table name must be a simple SQL identifier.", nameof(options));
        }

        if(options.PollInterval <= TimeSpan.Zero ||
           options.VisibilityTimeout <= TimeSpan.Zero ||
           options.RetryDelay < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(options), "Poll and visibility timeouts must be greater than zero; retry delay must not be negative.");
        }

        if(options.MaxDeliveryCount < 1 || options.BatchSize < 1 || options.CommandTimeoutSeconds < 1) {
            throw new ArgumentOutOfRangeException(nameof(options), "MaxDeliveryCount, BatchSize, and CommandTimeoutSeconds must be at least 1.");
        }
    }

    private static bool IsIdentifier(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        Regex.IsMatch(value, "^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}
