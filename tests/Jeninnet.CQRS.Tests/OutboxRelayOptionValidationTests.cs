//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class OutboxRelayOptionValidationTests {
    [TestMethod]
    public void Validate_Rejects_Each_OutOfRange_Option() {
        AssertRejected(new OutboxRelayOptions { BatchSize = 0 });
        AssertRejected(new OutboxRelayOptions { PollInterval = TimeSpan.Zero }, requirePollInterval: true);
        AssertRejected(new OutboxRelayOptions { LeaseDuration = TimeSpan.Zero });
        AssertRejected(new OutboxRelayOptions { MaxAttempts = 0 });
        AssertRejected(new OutboxRelayOptions { InitialRetryDelay = TimeSpan.Zero });
        AssertRejected(new OutboxRelayOptions { MaxRetryDelay = TimeSpan.FromSeconds(1), InitialRetryDelay = TimeSpan.FromSeconds(2) });
        AssertRejected(new OutboxRelayOptions { BackoffMultiplier = 0 });
    }

    [TestMethod]
    public void Validate_Accepts_A_Zero_PollInterval_When_It_Is_Not_Required() {
        var options = new OutboxRelayOptions { PollInterval = TimeSpan.Zero };

        var validated = OutboxRelayOptionValidation.Validate(options, requirePollInterval: false);

        MSTestAssertions.That(() => validated.Should().BeSameAs(options));
    }

    private static void AssertRejected(OutboxRelayOptions options, bool requirePollInterval = false) {
        MSTestAssertions.That(() => FluentActions.Invoking(() => OutboxRelayOptionValidation.Validate(options, requirePollInterval))
            .Should().ThrowExactly<ArgumentOutOfRangeException>());
    }
}
