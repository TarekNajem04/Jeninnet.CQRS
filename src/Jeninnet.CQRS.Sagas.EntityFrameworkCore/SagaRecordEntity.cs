//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Sagas.EntityFrameworkCore;

/// <summary>
/// One durable saga row: the composite key (tenant id + state type + saga id), the serialized
/// state, and the version token. State bytes are produced by the configured
/// <see cref="Serialization.IMessageSerializer"/>, so custom formats behave like the in-memory store.
/// </summary>
public sealed class SagaRecordEntity : SagaStateRecordBase;
