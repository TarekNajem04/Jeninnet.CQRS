//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.Grpc;

/// <summary>
/// Server-side gRPC service that routes envelopes to active server-streaming subscribers. Send is
/// point-to-point; publish fans out to every subscriber for the message type and subject.
/// </summary>
/// <remarks>
/// Map the service with <c>MapCqrsGrpc()</c>, which requires authorization by default. Pass
/// <c>allowAnonymous: true</c> only for a local, trusted relay. Every subscriber receives every
/// published envelope for its key, so run separate services when tenants must not share a relay.
/// </remarks>
internal sealed class CqrsGrpcService(GrpcSubscriptionRegistry registry) : CqrsTransport.CqrsTransportBase {
    private readonly GrpcSubscriptionRegistry _registry = registry ?? throw new ArgumentNullException(nameof(registry));

    /// <inheritdoc />
    public override async Task<TransportReply> Send(TransportRequest request, ServerCallContext context) {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);

        Validate(request);
        var key = GrpcSubscriptionRegistry.Key(request.MessageType, request.Subject);
        var isSend = string.Equals(request.DeliveryMode, "send", StringComparison.Ordinal);

        if(!isSend) {
            // Publish is fan-out by contract: an empty subscriber set is a successful no-op, not an
            // error. Use Send when a connected consumer is required.
            await _registry.PublishAsync(key, request, context.CancellationToken).ConfigureAwait(false);

            return new TransportReply { Accepted = true };
        }

        var accepted = await _registry.SendAsync(key, request, context.CancellationToken).ConfigureAwait(false);

        return accepted
            ? new TransportReply { Accepted = true }
            : new TransportReply {
                Accepted = false,
                Error = "No subscriber is connected for this message type and subject.",
            };
    }

    /// <inheritdoc />
    public override async Task Subscribe(
        SubscribeRequest request,
        IServerStreamWriter<TransportMessage> responseStream,
        ServerCallContext context) {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(responseStream);
        ArgumentNullException.ThrowIfNull(context);

        if(string.IsNullOrWhiteSpace(request.MessageType) ||
           string.IsNullOrWhiteSpace(request.Subject) ||
           string.IsNullOrWhiteSpace(request.SubscriberId)) {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "MessageType, Subject, and SubscriberId are required."));
        }

        var key = GrpcSubscriptionRegistry.Key(request.MessageType, request.Subject);
        var subscriber = _registry.Register(key, request.SubscriberId, responseStream);

        try {
            if(!await subscriber.TryWriteAckAsync(context.CancellationToken).ConfigureAwait(false)) {
                throw new RpcException(new Status(StatusCode.Unavailable, "The subscription stream could not be acknowledged."));
            }

            await Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken).ConfigureAwait(false);
        }
        catch(OperationCanceledException) {
            // The client closed the stream or the call deadline elapsed.
        }
        finally {
            _registry.Unregister(key, subscriber);
        }
    }

    private static void Validate(TransportRequest request) {
        if(string.IsNullOrWhiteSpace(request.MessageType)) {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "MessageType is required."));
        }

        if(string.IsNullOrWhiteSpace(request.Subject)) {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Subject is required."));
        }

        if(!string.IsNullOrWhiteSpace(request.DeliveryMode) &&
           !string.Equals(request.DeliveryMode, "send", StringComparison.Ordinal) &&
           !string.Equals(request.DeliveryMode, "publish", StringComparison.Ordinal)) {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "DeliveryMode must be 'send' or 'publish'."));
        }
    }
}
