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
/// after the handler succeeds, and dead-lettered after <see cref="SqlTransportOptionsBase.MaxDeliveryCount"/>.
/// Delivery is at-least-once; the table is shared by all consumer endpoints in the application.
/// </summary>
public sealed class SqlServerTransport : SqlQueueTransportBase {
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
        ITransportFaultInjector? faults = null)
        : base(BuildInner(options, serializer, handlers, namingConvention, deadLetters, receivePipeline, observers, faults)) {
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Major Code Smell",
        "S107:Methods should not have too many parameters",
        Justification = "Mirrors the public DI constructor; the optional services are resolved independently.")]
    private static SqlQueueTransport BuildInner(
        IOptions<SqlServerTransportOptions> options,
        IMessageSerializer serializer,
        IEnumerable<IMessageTransportHandler> handlers,
        TransportNamingConvention namingConvention,
        IDeadLetterStore deadLetters,
        ReceiveFilterPipeline? receivePipeline,
        MessageObserverInvoker? observers,
        ITransportFaultInjector? faults) {
        Guard.NotNull(options);
        Guard.NotNull(namingConvention);

        var value = options.Value;
        var settings = SqlTransportSettingsFactory.Create(
            value.ConnectionString,
            value.SchemaName,
            value.TableName,
            value,
            () => new SqlConnection(value.ConnectionString),
            namingConvention,
            "SQL Server");

        return new SqlQueueTransport(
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
}
