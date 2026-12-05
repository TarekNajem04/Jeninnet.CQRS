//
// Copyright (c) Jeninnet.
// Licensed under the MIT License.
//

using Jeninnet.Assertions;
using Jeninnet.Assertions.MSTest;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Company.Namespace;

[TestClass]
public sealed class FeatureNameQueryTests {
    [TestMethod]
    public async Task HandleAsync_ReturnsValue() {
        var result = await new FeatureNameQueryHandler().HandleAsync(new FeatureNameQuery("value"), default);
        MSTestAssertions.That(() => result.Should().Be("value"));
    }
}
