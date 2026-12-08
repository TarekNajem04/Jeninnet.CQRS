//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
#if !NETSTANDARD2_0
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Jeninnet.CQRS.Transport.SignalR;

/// <summary>
/// Minimal relay hub for <see cref="SignalRTransport"/>. It owns no queue and no state: a
/// <c>Send</c> returns the envelope to the calling connection, while <c>Publish</c> fans it out to
/// the tenant/type group the caller belongs to. For server-initiated messages, resolve
/// <see cref="IHubContext{THub}"/> and call the delivery method directly.
/// </summary>
/// <remarks>
/// The hub is authorized by default: only authenticated callers may invoke <c>Send</c>,
/// <c>Publish</c>, or <c>Subscribe</c>, or receive deliveries. Map it with
/// <c>MapCqrsSignalRHub</c>; pass <c>allowAnonymous: true</c> only for a local, trusted relay.
/// A client joins the groups declared by its subscriptions; a publish reaches only the group
/// that matches the envelope's tenant and message type, so tenants do not share a relay by
/// default. Override <see cref="CanSubscribe"/> in a derived hub to bind a subscription request
/// to the caller's tenant claim. SignalR delivery is ephemeral and at-most-once across live
/// connections; a client that is disconnected misses messages. Use an outbox/relay for durable
/// handoff and configure a backplane (for example Redis) when more than one server hosts the hub.
/// </remarks>
[Authorize]
public class CqrsTransportHub : Hub {
    /// <summary>Returns an envelope to the calling connection.</summary>
    /// <param name="envelope">The serialized envelope.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    public Task Send(SignalRWireEnvelope envelope, CancellationToken cancellationToken = default) {
        Guard.NotNull(envelope);

        return Clients.Caller.SendAsync(SignalRTransportProtocol.DeliveryMethod, envelope, cancellationToken);
    }

    /// <summary>Fans an envelope out to the clients subscribed to its tenant/type group.</summary>
    /// <param name="envelope">The serialized envelope.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    public Task Publish(SignalRWireEnvelope envelope, CancellationToken cancellationToken = default) {
        Guard.NotNull(envelope);

        var group = SignalRTransportProtocol.GroupName(envelope.MessageType, envelope.TenantId);

        return Clients.Group(group).SendAsync(SignalRTransportProtocol.DeliveryMethod, envelope, cancellationToken);
    }

    /// <summary>
    /// Joins the calling connection to the tenant/type groups it consumes. The relay never sends
    /// a published envelope to a connection that did not subscribe.
    /// </summary>
    /// <param name="messageTypes">The wire message types to receive; must not be empty.</param>
    /// <param name="tenantId">The tenant partition, or <see langword="null"/> for unscoped messages.</param>
    /// <param name="cancellationToken">Cancels the subscription.</param>
    public async Task SubscribeAsync(
        IReadOnlyList<string> messageTypes,
        string? tenantId = null,
        CancellationToken cancellationToken = default) {
        Guard.NotNull(messageTypes);

        if(messageTypes.Count == 0) {
            throw new HubException("At least one message type is required.");
        }

        if(!CanSubscribe(tenantId)) {
            throw new HubException("The caller is not allowed to subscribe to this tenant.");
        }

        foreach(var messageType in messageTypes) {
            if(string.IsNullOrWhiteSpace(messageType)) {
                throw new HubException("A message type must not be empty.");
            }

            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                SignalRTransportProtocol.GroupName(messageType, tenantId),
                cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Authorizes one subscription request. The default allows every authenticated caller; derive
    /// from the hub and compare <paramref name="tenantId"/> with the caller's tenant claim to
    /// enforce tenant isolation.
    /// </summary>
    /// <param name="tenantId">The requested tenant partition, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the caller may join the group.</returns>
    protected virtual bool CanSubscribe(string? tenantId) => true;
}
#endif
