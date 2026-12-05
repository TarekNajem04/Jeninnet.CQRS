//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.CQRS.Interfaces;

namespace Company.Namespace;

public sealed record FeatureNameCommand(string Value) : ICommand<string>;
