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

    private static Task<IReadOnlyList<Diagnostic>> AnalyzeAsync(string source) =>
        AnalyzerTestHost.GetAnalyzerDiagnosticsAsync(HEADER + source);
}
