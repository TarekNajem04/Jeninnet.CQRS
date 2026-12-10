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

    /// <summary>An NServiceBus message handler or timeout handler is used.</summary>
    public const string NSERVICEBUS_HANDLER_ID = "CQRS0014";

    /// <summary>An NServiceBus saga type or saga registration is used.</summary>
    public const string NSERVICEBUS_SAGA_ID = "CQRS0015";

    /// <summary>An NServiceBus endpoint start/stop hook is used.</summary>
    public const string NSERVICEBUS_STARTUP_ID = "CQRS0016";

    /// <summary>An NServiceBus outbox registration is used.</summary>
    public const string NSERVICEBUS_OUTBOX_ID = "CQRS0017";

    /// <summary>A Rebus message handler is used.</summary>
    public const string REBUS_HANDLER_ID = "CQRS0018";

    /// <summary>A Rebus saga type or saga registration is used.</summary>
    public const string REBUS_SAGA_ID = "CQRS0019";

    /// <summary>A Rebus outbox registration is used.</summary>
    public const string REBUS_OUTBOX_ID = "CQRS0020";

    /// <summary>A CAP subscriber contract or subscription attribute is used.</summary>
    public const string CAP_SUBSCRIBER_ID = "CQRS0021";

    /// <summary>A CAP service registration is used.</summary>
    public const string CAP_REGISTRATION_ID = "CQRS0022";

    private const string CATEGORY = "Usage";
    private const string MIGRATION_CATEGORY = "Migration";
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Minor Code Smell",
        "S1075:URIs should not be hardcoded",
        Justification = "The analyzer help link is a published documentation URL, not a configurable endpoint.")]
    private const string MIGRATION_GUIDE_URL =
        "https://tareknajem04.github.io/Jeninnet.CQRS/guides/migration-mediatr-masstransit.html";
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Minor Code Smell",
        "S1075:URIs should not be hardcoded",
        Justification = "The analyzer help link is a published documentation URL, not a configurable endpoint.")]
    private const string SECOND_TIER_GUIDE_URL =
        "https://tareknajem04.github.io/Jeninnet.CQRS/guides/migration-nservicebus-rebus-cap.html";
    private const string NSERVICEBUS_HANDLER_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#handlers";
    private const string NSERVICEBUS_SAGA_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#sagas-timeouts-and-compensation";
    private const string NSERVICEBUS_STARTUP_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#hosting-and-startup";
    private const string NSERVICEBUS_OUTBOX_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#outbox-inbox-and-recovery";
    private const string REBUS_HANDLER_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#bus-configuration-and-handlers";
    private const string REBUS_SAGA_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#sagas-and-deferred-work";
    private const string REBUS_OUTBOX_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#outbox-and-persistence";
    private const string CAP_SUBSCRIBER_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#subscribe-and-filters";
    private const string CAP_REGISTRATION_GUIDE_URL = SECOND_TIER_GUIDE_URL + "#outbox-idempotency-and-dashboard";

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

    /// <summary>Gets the NServiceBus handler migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor NServiceBusHandler = new(
        NSERVICEBUS_HANDLER_ID,
        "NServiceBus handler detected",
        "'{0}' uses NServiceBus handler '{1}'; move envelope handling to IMessageTransportHandler and dispatch to a command or notification handler",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "NServiceBus handlers combine transport receipt with application work. In Jeninnet.CQRS the transport delivers a TransportEnvelope to IMessageTransportHandler, which deserializes the payload and dispatches an application command or notification. NServiceBus sagas use SagaStateMachine<TState,TEvent> instead.",
        helpLinkUri: NSERVICEBUS_HANDLER_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the NServiceBus saga migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor NServiceBusSaga = new(
        NSERVICEBUS_SAGA_ID,
        "NServiceBus saga detected",
        "NServiceBus saga '{0}' detected; rebuild it as SagaStateMachine<TState,TEvent> with Correlate<TMessage> transitions",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "NServiceBus saga state, correlation, timeouts, completion, and compensation map to an explicit SagaStateMachine<TState,TEvent> transition table. Declare Initially/InState, terminal targets, timeouts, and compensation steps rather than relying on conventions.",
        helpLinkUri: NSERVICEBUS_SAGA_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the NServiceBus startup-hook migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor NServiceBusStartup = new(
        NSERVICEBUS_STARTUP_ID,
        "NServiceBus startup hook detected",
        "'{0}' uses NServiceBus startup hook '{1}'; move start/stop work to IHostedService",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "NServiceBus endpoint start/stop hooks map to the generic host IHostedService lifetime. Keep startup work explicit and cancellable through the host.",
        helpLinkUri: NSERVICEBUS_STARTUP_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the NServiceBus outbox migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor NServiceBusOutbox = new(
        NSERVICEBUS_OUTBOX_ID,
        "NServiceBus outbox registration detected",
        "NServiceBus outbox registration '{0}' detected; review AddCqrsNotificationOutbox/AddCqrsEfNotificationOutbox and AddCqrsOutboxRelay<TTransport>",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "NServiceBus EnableOutbox maps to the Jeninnet.CQRS notification or command outbox plus the inbox. Delivery remains at-least-once; review the transaction boundary and keep handlers idempotent.",
        helpLinkUri: NSERVICEBUS_OUTBOX_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the Rebus handler migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor RebusHandler = new(
        REBUS_HANDLER_ID,
        "Rebus handler detected",
        "'{0}' uses Rebus handler '{1}'; move envelope handling to IMessageTransportHandler and dispatch to a command or notification handler",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Rebus handlers combine transport receipt with application work. In Jeninnet.CQRS the transport delivers a TransportEnvelope to IMessageTransportHandler, which deserializes the payload and dispatches an application command or notification.",
        helpLinkUri: REBUS_HANDLER_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the Rebus saga migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor RebusSaga = new(
        REBUS_SAGA_ID,
        "Rebus saga detected",
        "Rebus saga '{0}' detected; rebuild it as SagaStateMachine<TState,TEvent> with Correlate<TMessage> transitions",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Rebus Saga<TData>, IAmInitiatedBy, and CorrelateMessages map to an explicit SagaStateMachine<TState,TEvent> with Initially/InState transitions. Declare timeouts, terminal targets, and compensation steps explicitly.",
        helpLinkUri: REBUS_SAGA_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the Rebus outbox migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor RebusOutbox = new(
        REBUS_OUTBOX_ID,
        "Rebus outbox registration detected",
        "Rebus outbox registration '{0}' detected; review AddCqrsNotificationOutbox/AddCqrsEfNotificationOutbox and inbox semantics",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Rebus .Outbox(...) maps to the Jeninnet.CQRS notification or command outbox plus the inbox. Delivery remains at-least-once; review the transaction boundary and keep handlers idempotent.",
        helpLinkUri: REBUS_OUTBOX_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the CAP subscriber migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor CapSubscriber = new(
        CAP_SUBSCRIBER_ID,
        "CAP subscriber detected",
        "'{0}' is a CAP subscriber; move topic binding to IMessageTransportHandler and dispatch to a command or notification handler",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "CAP ICapSubscribe and [CapSubscribe] bind a topic to a method. In Jeninnet.CQRS the transport handler owns the subscription and dispatches an application contract; the topic-to-type mapping belongs in the transport adapter or topology.",
        helpLinkUri: CAP_SUBSCRIBER_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);

    /// <summary>Gets the CAP registration migration diagnostic.</summary>
    public static readonly DiagnosticDescriptor CapRegistration = new(
        CAP_REGISTRATION_ID,
        "CAP registration detected",
        "CAP registration '{0}' detected; review AddCqrsTransactionBehavior, notification/command outbox, inbox, and the admin dashboard",
        MIGRATION_CATEGORY,
        DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "CAP AddCap bundles transport, outbox, and dashboard registration. In Jeninnet.CQRS these are separate registrations: a transport extension, transaction behavior, notification or command outbox, inbox, and the admin dashboard. Delivery remains at-least-once.",
        helpLinkUri: CAP_REGISTRATION_GUIDE_URL,
        customTags: WellKnownDiagnosticTags.Telemetry);
}
