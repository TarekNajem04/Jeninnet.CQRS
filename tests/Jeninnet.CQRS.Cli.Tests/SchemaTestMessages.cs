//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Cli.Tests;

/// <summary>A message used by the schema generator and compatibility tests.</summary>
[MessageVersion(2)]
[MessageSchemaOwner("orders-team")]
public sealed record SchemaOrderPlaced(
    Guid OrderId,
    decimal Amount,
    string? Note,
    IReadOnlyList<string> Tags,
    SchemaPriority Priority);

/// <summary>A command used by the AsyncAPI export tests.</summary>
[MessageVersion(1)]
[MessageSchemaOwner("orders-team")]
public sealed record SchemaCreateOrder(Guid OrderId, decimal Amount) : ICommand;

/// <summary>An event used by the AsyncAPI export tests.</summary>
[MessageVersion(1)]
[MessageSchemaOwner("orders-team")]
public sealed record SchemaOrderCreated(Guid OrderId, decimal Amount) : IEvent;

/// <summary>An enum used by the schema test message.</summary>
public enum SchemaPriority {
    /// <summary>Standard delivery.</summary>
    Standard = 0,

    /// <summary>Express delivery.</summary>
    Express = 1,
}
