//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers;

/// <summary>
/// Diagnostic descriptors for Jeninnet.CQRS handler-misuse analyzers.
/// </summary>
public static class DiagnosticDescriptors {
    /// <summary>Two or more handlers claim the same message.</summary>
    public const string DUPLICATE_HANDLER_ID = "CQRS0001";

    /// <summary>A handler never forwards its cancellation token.</summary>
    public const string UNUSED_CANCELLATION_TOKEN_ID = "CQRS0002";

    /// <summary>One handler class claims more than one message.</summary>
    public const string MULTIPLE_MESSAGES_ID = "CQRS0003";

    /// <summary>A MediatR request, handler, notification, or behavior contract is used.</summary>
    public const string MEDIATR_CONTRACT_ID = "CQRS0010";

    /// <summary>A MassTransit consumer contract is used.</summary>
    public const string MASSTRANSIT_CONSUMER_ID = "CQRS0011";

    /// <summary>A MassTransit state machine is used.</summary>
    public const string MASSTRANSIT_SAGA_ID = "CQRS0012";

    /// <summary>A MassTransit outbox registration is used.</summary>
    public const string MASSTRANSIT_OUTBOX_ID = "CQRS0013";

    private const string CATEGORY = "Usage";
    private const string MIGRATION_CATEGORY = "Migration";
    private const string MIGRATION_GUIDE_URL =
        "https://tareknajem04.github.io/Jeninnet.CQRS/guides/migration-mediatr-masstransit.html";

    /// <summary>Gets the duplicate-handler diagnostic.</summary>
    public static readonly DiagnosticDescriptor DuplicateHandler = new(
        DUPLICATE_HANDLER_ID,
        "Duplicate handler",
        "Message '{0}' has more than one handler ('{1}' and '{2}'); registration order decides which one runs",
        CATEGORY,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Two handlers for the same message make dispatch ambiguous: only one wins, chosen by registration order. Keep a single handler per message.",
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    /// <summary>Gets the unused-cancellation-token diagnostic.</summary>
    public static readonly DiagnosticDescriptor UnusedCancellationToken = new(
        UNUSED_CANCELLATION_TOKEN_ID,
        "CancellationToken is never used",
        "Parameter '{0}' is never forwarded; pass it to the awaited call or remove it if cancellation is intentionally unsupported",
        CATEGORY,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A handler that ignores its cancellation token cannot be cancelled. Forward the token to the awaited operation.");

    /// <summary>Gets the multiple-messages diagnostic.</summary>
    public static readonly DiagnosticDescriptor MultipleMessages = new(
        MULTIPLE_MESSAGES_ID,
        "Handler handles multiple messages",
        "'{0}' handles both '{1}' and '{2}'; split it into one handler per message",
        CATEGORY,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "One handler class claiming several messages is usually a copy-paste mistake and complicates registration. Prefer one handler per message.");

    /// <summary>Gets the MediatR migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor MediatRContract = new(
        MEDIATR_CONTRACT_ID,
        "MediatR contract detected",
        "'{0}' uses MediatR '{1}'; map it to Jeninnet.CQRS '{2}'",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "MediatR requests, handlers, notifications, and behaviors have direct Jeninnet.CQRS equivalents. Review whether the message is a command or a query before applying the code fix.",
        helpLinkUri: MIGRATION_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the MassTransit consumer migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor MassTransitConsumer = new(
        MASSTRANSIT_CONSUMER_ID,
        "MassTransit consumer detected",
        "'{0}' implements MassTransit consumer '{1}'; move envelope handling to IMessageTransportHandler and dispatch to a command or notification handler",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "MassTransit consumers combine transport consumption with application handling. In Jeninnet.CQRS the transport delivers a TransportEnvelope to IMessageTransportHandler, which deserializes and dispatches to an application handler.",
        helpLinkUri: MIGRATION_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the MassTransit saga migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor MassTransitSaga = new(
        MASSTRANSIT_SAGA_ID,
        "MassTransit state machine detected",
        "'{0}' derives from MassTransit state machine '{1}'; map it to SagaStateMachine<TState,TEvent> with Correlate<TMessage> transitions",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "MassTransit sagas map to an explicit SagaStateMachine<TState,TEvent> transition table with Correlate<TMessage> declarations for correlation and transitions.",
        helpLinkUri: MIGRATION_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the MassTransit outbox migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor MassTransitOutbox = new(
        MASSTRANSIT_OUTBOX_ID,
        "MassTransit outbox registration detected",
        "MassTransit outbox call '{0}' detected; use AddCqrsNotificationOutbox/AddCqrsEfNotificationOutbox and AddCqrsOutboxRelay<TTransport> after review",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "The Jeninnet.CQRS notification outbox stages INotification publications; use the transport relay when staged notifications must reach a broker. Review command-send semantics before removing the MassTransit outbox.",
        helpLinkUri: MIGRATION_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);
}
