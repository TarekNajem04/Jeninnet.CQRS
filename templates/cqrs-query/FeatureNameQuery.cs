//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Interfaces;

namespace Company.Namespace;

public sealed record FeatureNameQuery(string Value) : IQuery<string>;
