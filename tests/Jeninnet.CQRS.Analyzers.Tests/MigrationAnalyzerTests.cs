//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Analyzers.Tests;

[TestClass]
public sealed class MigrationAnalyzerTests {
    private const string HEADER =
        """
        #nullable enable
        using System;
        using System.Threading;
        using System.Threading.Tasks;

        """;

    private const string MEDIATR_STUBS =
        """
        namespace MediatR {
            public interface IRequest<TResponse> { }
            public interface IRequest { }
            public interface IRequestHandler<TRequest, TResponse> {
                Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
            }
            public interface IRequestHandler<TRequest> {
                Task Handle(TRequest request, CancellationToken cancellationToken);
            }
            public interface INotification { }
            public interface INotificationHandler<TNotification> where TNotification : INotification {
                Task Handle(TNotification notification, CancellationToken cancellationToken);
            }
            public interface IPipelineBehavior<TRequest, TResponse> {
                Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
            }
        }

        """;

    private const string MASSTRANSIT_STUBS =
        """
        using MassTransit;

        namespace MassTransit {
            public interface IConsumer<TMessage> {
                Task Consume(ConsumeContext<TMessage> context);
            }
            public interface ConsumeContext<TMessage> { }
            public abstract class MassTransitStateMachine<TState> where TState : class { }
            public sealed class BusRegistrationConfigurator { }
            public static class OutboxRegistration {
                public static void AddEntityFrameworkOutbox<TContext>(this BusRegistrationConfigurator builder) { }
                public static void UseBusOutbox(this BusRegistrationConfigurator builder) { }
            }
        }

        """;

    private const string NSERVICEBUS_STUBS =
        """
        namespace NServiceBus {
            public interface IHandleMessages<TMessage> { }
            public interface IAmStartedByMessages<TMessage> { }
            public interface IHandleTimeouts<TTimeout> { }
            public abstract class Saga<TData> where TData : class { }
            public abstract class Saga { }
            public interface IWantToRunWhenEndpointStartsAndStops { }
            public interface IAmAStartup { }
            public sealed class EndpointConfiguration { }
            public static class OutboxRegistration {
                public static void EnableOutbox(this EndpointConfiguration configuration) { }
            }
            public static class SagaRegistration {
                public static void AddSaga<TSaga>(this EndpointConfiguration configuration) { }
            }
        }

        """;

    private const string REBUS_STUBS =
        """
        namespace Rebus.Handlers {
            public interface IHandleMessages<TMessage> { }
        }

        namespace Rebus {
            public abstract class Saga<TData> where TData : class { }
            public interface IAmInitiatedBy<TMessage> { }
            public sealed class OptionsConfigurer { }
            public static class RebusRegistration {
                public static void Outbox(this OptionsConfigurer configuration, Action<object> outbox) { }
                public static void Sagas(this OptionsConfigurer configuration, Action<object> sagas) { }
            }
        }

        """;

    private const string CAP_STUBS =
        """
        namespace DotNetCore.CAP {
            public interface ICapSubscribe { }
            [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
            public sealed class CapSubscribeAttribute : Attribute {
                public CapSubscribeAttribute(string name) => Name = name;
                public string Name { get; }
            }
            public sealed class CapOptions { }
            public sealed class CapBuilder { }
        }

        namespace Microsoft.Extensions.DependencyInjection {
            public static class CapServiceCollectionExtensions {
                public static DotNetCore.CAP.CapBuilder AddCap(
                    this object services,
                    Action<DotNetCore.CAP.CapOptions> configure) => new();
            }
        }

        """;

    [TestMethod]
    public async Task MediatRRequestAndHandler_ReportThePortableContractsAsync() {
        const string source =
            """
            public sealed record CreateOrder(string Id) : MediatR.IRequest<string>;

            public sealed class CreateOrderHandler : MediatR.IRequestHandler<CreateOrder, string> {
                public Task<string> Handle(CreateOrder request, CancellationToken cancellationToken) =>
                    Task.FromResult(request.Id);
            }
            """;

        var diagnostics = await AnalyzeAsync(MEDIATR_STUBS + source);

        var matching = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0010").ToList();
        MSTestAssertions.That(() => matching.Should().HaveCount(2));
        MSTestAssertions.That(() => matching.Should().OnlyContain(
            static diagnostic => diagnostic.Severity == DiagnosticSeverity.Info));
        MSTestAssertions.That(() => matching.Select(static diagnostic => diagnostic.Properties["MediatRType"]!)
            .Should().Contain("IRequestHandler"));
        MSTestAssertions.That(() => matching.Select(static diagnostic => diagnostic.Properties["MediatRType"]!)
            .Should().Contain("IRequest"));
    }

    [TestMethod]
    public async Task MediatRNotificationAndBehavior_ReportEachContractAsync() {
        const string source =
            """
            public sealed record OrderPlaced(string OrderId) : MediatR.INotification;

            public sealed class OrderPlacedHandler : MediatR.INotificationHandler<OrderPlaced> {
                public Task Handle(OrderPlaced notification, CancellationToken cancellationToken) =>
                    Task.CompletedTask;
            }

            public sealed class TimingBehavior : MediatR.IPipelineBehavior<OrderPlaced, string> {
                public Task<string> Handle(OrderPlaced request, CancellationToken cancellationToken) =>
                    Task.FromResult(request.OrderId);
            }
            """;

        var diagnostics = await AnalyzeAsync(MEDIATR_STUBS + source);

        var matching = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0010").ToList();
        MSTestAssertions.That(() => matching.Should().HaveCount(3));
        MSTestAssertions.That(() => matching.Select(static diagnostic => diagnostic.Properties["MediatRType"]!)
            .Should().BeEquivalentTo("INotification", "INotificationHandler", "IPipelineBehavior"));
    }

    [TestMethod]
    public async Task MediatRLookalike_IsSilentAsync() {
        const string source =
            """
            namespace MyCompany.MediatR {
                public interface IRequest<TResponse> { }
                public interface IRequestHandler<TRequest, TResponse> { }
            }

            public sealed record CustomRequest : MyCompany.MediatR.IRequest<string>;

            public sealed class CustomHandler : MyCompany.MediatR.IRequestHandler<CustomRequest, string> { }
            """;

        var diagnostics = await AnalyzeAsync(MEDIATR_STUBS + source);

        MSTestAssertions.That(() => diagnostics.Should().BeEmpty());
    }

    [TestMethod]
    public async Task MassTransitConsumer_ReportsAndSplitsTransportFromHandlingAsync() {
        const string source =
            """
            public sealed record OrderPlaced(string OrderId);

            public sealed class OrderPlacedConsumer : MassTransit.IConsumer<OrderPlaced> {
                public Task Consume(MassTransit.ConsumeContext<OrderPlaced> context) =>
                    Task.CompletedTask;
            }
            """;

        var diagnostics = await AnalyzeAsync(MASSTRANSIT_STUBS + source);

        var matching = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0011").ToList();
        MSTestAssertions.That(() => matching.Should().HaveCount(1));
        MSTestAssertions.That(() => matching[0].GetMessage().Should().Contain("IMessageTransportHandler"));
    }

    [TestMethod]
    public async Task MassTransitSaga_ReportsTheStateMachineAsync() {
        const string source =
            """
            public sealed class OrderState { }

            public sealed class OrderStateMachine : MassTransit.MassTransitStateMachine<OrderState> { }
            """;

        var diagnostics = await AnalyzeAsync(MASSTRANSIT_STUBS + source);

        var matching = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0012").ToList();
        MSTestAssertions.That(() => matching.Should().HaveCount(1));
        MSTestAssertions.That(() => matching[0].GetMessage().Should().Contain("SagaStateMachine"));
    }

    [TestMethod]
    public async Task MassTransitOutbox_ReportsTheRegistrationCallAsync() {
        const string source =
            """
            public static class Registration {
                public static void Configure() {
                    var builder = new MassTransit.BusRegistrationConfigurator();
                    builder.AddEntityFrameworkOutbox<object>();
                    builder.UseBusOutbox();
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(MASSTRANSIT_STUBS + source);

        var matching = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0013").ToList();
        MSTestAssertions.That(() => matching.Should().HaveCount(2));
    }

    [TestMethod]
    public async Task MassTransitLookalikeAndCustomOutbox_AreSilentAsync() {
        const string source =
            """
            namespace MyCompany.MassTransit {
                public interface IConsumer<TMessage> { }
                public abstract class MassTransitStateMachine<TState> where TState : class { }
            }

            namespace MyCompany {
                public static class CustomOutboxRegistration {
                    public static void AddCustomOutbox(this global::MassTransit.BusRegistrationConfigurator builder) { }
                }

                public static class Registration {
                    public static void Configure() {
                        var builder = new global::MassTransit.BusRegistrationConfigurator();
                        builder.AddCustomOutbox();
                    }
                }
            }

            public sealed record LocalMessage(string Id);
            public sealed class LocalConsumer : MyCompany.MassTransit.IConsumer<LocalMessage> { }
            public sealed class LocalState { }
            public sealed class LocalSaga : MyCompany.MassTransit.MassTransitStateMachine<LocalState> { }
            """;

        var diagnostics = await AnalyzeAsync(MASSTRANSIT_STUBS + source);

        MSTestAssertions.That(() => diagnostics.Should().BeEmpty());
    }

    [TestMethod]
    public async Task NServiceBusHandler_ReportsAndSplitsTransportFromHandlingAsync() {
        const string source =
            """
            public sealed class OrderPlacedHandler : NServiceBus.IHandleMessages<string> { }
            """;

        var diagnostics = await AnalyzeAsync(NSERVICEBUS_STUBS + source);

        var matching = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0014").ToList();
        MSTestAssertions.That(() => matching.Should().HaveCount(1));
        MSTestAssertions.That(() => matching[0].GetMessage().Should().Contain("IMessageTransportHandler"));
        MSTestAssertions.That(() => matching[0].Descriptor.HelpLinkUri.Should().EndWith("#handlers"));
    }

    [TestMethod]
    public async Task NServiceBusSagaAndRegistration_ReportTheSagaAsync() {
        const string source =
            """
            public sealed class OrderState { }

            public sealed class OrderSaga : NServiceBus.Saga<OrderState>, NServiceBus.IAmStartedByMessages<string> { }

            public static class Registration {
                public static void Configure(NServiceBus.EndpointConfiguration configuration) {
                    NServiceBus.SagaRegistration.AddSaga<OrderSaga>(configuration);
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(NSERVICEBUS_STUBS + source);

        var sagaDiagnostics = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0015").ToList();
        MSTestAssertions.That(() => sagaDiagnostics.Should().HaveCount(2));
        MSTestAssertions.That(() => sagaDiagnostics.Should().OnlyContain(
            static diagnostic => diagnostic.Descriptor.HelpLinkUri.EndsWith("#sagas-timeouts-and-compensation", StringComparison.Ordinal)));
        MSTestAssertions.That(() => diagnostics.Should().NotContain(
            static diagnostic => diagnostic.Id == "CQRS0014"));
    }

    [TestMethod]
    public async Task NServiceBusStartupAndOutbox_ReportHostingAndConsistencyAsync() {
        const string source =
            """
            public sealed class Startup : NServiceBus.IWantToRunWhenEndpointStartsAndStops { }

            public sealed class LegacyStartup : NServiceBus.IAmAStartup { }

            public static class Registration {
                public static void Configure(NServiceBus.EndpointConfiguration configuration) {
                    NServiceBus.OutboxRegistration.EnableOutbox(configuration);
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(NSERVICEBUS_STUBS + source);

        var startup = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0016").ToList();
        var outbox = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0017").ToList();

        MSTestAssertions.That(() => startup.Should().HaveCount(2));
        MSTestAssertions.That(() => startup.Should().OnlyContain(
            static diagnostic => diagnostic.Descriptor.HelpLinkUri.EndsWith("#hosting-and-startup", StringComparison.Ordinal)));
        MSTestAssertions.That(() => outbox.Should().HaveCount(1));
        MSTestAssertions.That(() => outbox[0].GetMessage().Should().Contain("AddCqrsNotificationOutbox"));
    }

    [TestMethod]
    public async Task RebusHandler_ReportsAndSplitsTransportFromHandlingAsync() {
        const string source =
            """
            public sealed class OrderPlacedHandler : Rebus.Handlers.IHandleMessages<string> { }
            """;

        var diagnostics = await AnalyzeAsync(REBUS_STUBS + source);

        var matching = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0018").ToList();
        MSTestAssertions.That(() => matching.Should().HaveCount(1));
        MSTestAssertions.That(() => matching[0].GetMessage().Should().Contain("IMessageTransportHandler"));
        MSTestAssertions.That(() => matching[0].Descriptor.HelpLinkUri.Should().EndWith("#bus-configuration-and-handlers"));
    }

    [TestMethod]
    public async Task RebusSagaAndRegistrations_ReportTheSagaAndOutboxAsync() {
        const string source =
            """
            public sealed class OrderState { }

            public sealed class OrderSaga : Rebus.Saga<OrderState>, Rebus.IAmInitiatedBy<string> { }

            public static class Registration {
                public static void Configure(Rebus.OptionsConfigurer configuration) {
                    Rebus.RebusRegistration.Sagas(configuration, _ => { });
                    Rebus.RebusRegistration.Outbox(configuration, _ => { });
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(REBUS_STUBS + source);

        var sagaDiagnostics = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0019").ToList();
        var outboxDiagnostics = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0020").ToList();

        MSTestAssertions.That(() => sagaDiagnostics.Should().HaveCount(2));
        MSTestAssertions.That(() => sagaDiagnostics.Should().OnlyContain(
            static diagnostic => diagnostic.Descriptor.HelpLinkUri.EndsWith("#sagas-and-deferred-work", StringComparison.Ordinal)));
        MSTestAssertions.That(() => outboxDiagnostics.Should().HaveCount(1));
        MSTestAssertions.That(() => diagnostics.Should().NotContain(
            static diagnostic => diagnostic.Id == "CQRS0018"));
    }

    [TestMethod]
    public async Task CapSubscriberAndRegistration_ReportTopicBindingAndCompositionAsync() {
        const string source =
            """
            public sealed class Subscriber : DotNetCore.CAP.ICapSubscribe {
                [DotNetCore.CAP.CapSubscribe("orders")]
                public void Handle() { }
            }

            public sealed class ControllerSubscriber {
                [DotNetCore.CAP.CapSubscribe("orders")]
                public void Handle() { }
            }

            [DotNetCore.CAP.CapSubscribe("orders")]
            public sealed class ClassSubscriber { }

            public static class Registration {
                public static void Configure() {
                    Microsoft.Extensions.DependencyInjection.CapServiceCollectionExtensions.AddCap(new object(), _ => { });
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(CAP_STUBS + source);

        var subscribers = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0021").ToList();
        var registrations = diagnostics.Where(static diagnostic => diagnostic.Id == "CQRS0022").ToList();

        MSTestAssertions.That(() => subscribers.Should().HaveCount(3));
        MSTestAssertions.That(() => subscribers.Should().OnlyContain(
            static diagnostic => diagnostic.Descriptor.HelpLinkUri.EndsWith("#subscribe-and-filters", StringComparison.Ordinal)));
        MSTestAssertions.That(() => registrations.Should().HaveCount(1));
        MSTestAssertions.That(() => registrations[0].Descriptor.HelpLinkUri.Should().EndWith("#outbox-idempotency-and-dashboard"));
    }

    [TestMethod]
    public async Task SecondTierLookalikes_AreSilentAsync() {
        const string source =
            """
            namespace MyCompany.NServiceBus {
                public interface IHandleMessages<TMessage> { }
                public abstract class Saga<TData> where TData : class { }
                public interface IWantToRunWhenEndpointStartsAndStops { }
                public sealed class EndpointConfiguration { }
                public static class Registration {
                    public static void EnableOutbox(this EndpointConfiguration configuration) { }
                    public static void AddSaga<TSaga>(this EndpointConfiguration configuration) { }
                }
            }

            namespace MyCompany.Rebus.Handlers {
                public interface IHandleMessages<TMessage> { }
            }

            namespace MyCompany.Rebus {
                public abstract class Saga<TData> where TData : class { }
                public interface IAmInitiatedBy<TMessage> { }
                public sealed class OptionsConfigurer { }
                public static class Registration {
                    public static void Outbox(this OptionsConfigurer configuration, Action<object> outbox) { }
                    public static void Sagas(this OptionsConfigurer configuration, Action<object> sagas) { }
                }
            }

            namespace MyCompany.DotNetCore.CAP {
                public interface ICapSubscribe { }
                [AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
                public sealed class CapSubscribeAttribute : Attribute {
                    public CapSubscribeAttribute(string name) { }
                }
                public sealed class CapOptions { }
            }

            namespace MyCompany.CAP {
                public static class Registration {
                    public static void AddCap(
                        this object services,
                        Action<MyCompany.DotNetCore.CAP.CapOptions> configure) { }
                }
            }

            public sealed class LocalNsbHandler : MyCompany.NServiceBus.IHandleMessages<string> { }
            public sealed class LocalNsbSaga : MyCompany.NServiceBus.Saga<object>, MyCompany.NServiceBus.IWantToRunWhenEndpointStartsAndStops { }
            public sealed class LocalRebusHandler : MyCompany.Rebus.Handlers.IHandleMessages<string> { }
            public sealed class LocalRebusSaga : MyCompany.Rebus.Saga<object>, MyCompany.Rebus.IAmInitiatedBy<string> { }
            public sealed class LocalCapSubscriber : MyCompany.DotNetCore.CAP.ICapSubscribe {
                [MyCompany.DotNetCore.CAP.CapSubscribe("x")]
                public void Handle() { }
            }
            public sealed class LocalController {
                [MyCompany.DotNetCore.CAP.CapSubscribe("x")]
                public void Handle() { }
            }

            public static class LocalRegistration {
                public static void Configure() {
                    var nsb = new MyCompany.NServiceBus.EndpointConfiguration();
                    MyCompany.NServiceBus.Registration.EnableOutbox(nsb);
                    MyCompany.NServiceBus.Registration.AddSaga<LocalNsbSaga>(nsb);

                    var rebus = new MyCompany.Rebus.OptionsConfigurer();
                    MyCompany.Rebus.Registration.Outbox(rebus, _ => { });
                    MyCompany.Rebus.Registration.Sagas(rebus, _ => { });

                    MyCompany.CAP.Registration.AddCap(new object(), _ => { });
                }
            }
            """;

        var diagnostics = await AnalyzeAsync(source);

        MSTestAssertions.That(() => diagnostics.Should().BeEmpty());
    }

    private static Task<IReadOnlyList<Diagnostic>> AnalyzeAsync(string source) =>
        AnalyzerTestHost.GetAnalyzerDiagnosticsAsync(HEADER + source);
}
