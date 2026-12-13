//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class ExceptionContractTests {
    [TestMethod]
    public void RequestTimeout_Reports_Request_Metadata() {
        var exception = new RequestTimeoutException("req-1", typeof(string), typeof(int), TimeSpan.FromSeconds(2));

        MSTestAssertions.That(() => exception.RequestId.Should().Be("req-1"));
        MSTestAssertions.That(() => exception.RequestType.Should().Be(typeof(string)));
        MSTestAssertions.That(() => exception.ResponseType.Should().Be(typeof(int)));
        MSTestAssertions.That(() => exception.Timeout.Should().Be(TimeSpan.FromSeconds(2)));
        MSTestAssertions.That(() => exception.Message.Should().Contain("req-1"));
    }

    [TestMethod]
    public void SchedulerMessageType_Reports_Schedule_Details() {
        var exception = new SchedulerMessageTypeException("Contoso.Message", "schedule-1");

        MSTestAssertions.That(() => exception.MessageType.Should().Be("Contoso.Message"));
        MSTestAssertions.That(() => exception.ScheduleKey.Should().Be("schedule-1"));
        MSTestAssertions.That(() => exception.Message.Should().Contain("schedule-1"));
    }

    [TestMethod]
    public void JobLeaseLost_Reports_Job_Id() {
        var exception = new JobLeaseLostException("job-1");

        MSTestAssertions.That(() => exception.JobId.Should().Be("job-1"));
        MSTestAssertions.That(() => exception.Message.Should().Contain("job-1"));
    }

    [TestMethod]
    public void UnknownContentType_Reports_Registered_Types() {
        var exception = new UnknownContentTypeException("application/xml", ["application/json"]);

        MSTestAssertions.That(() => exception.ContentType.Should().Be("application/xml"));
        MSTestAssertions.That(() => exception.SupportedContentTypes.Should().Equal(["application/json"]));
        MSTestAssertions.That(() => exception.Message.Should().Contain("application/json"));
    }

    [TestMethod]
    public void UnknownMessageVersion_Reports_Versions() {
        var exception = new UnknownMessageVersionException(typeof(string), 3, 1);

        MSTestAssertions.That(() => exception.MessageType.Should().Be(typeof(string)));
        MSTestAssertions.That(() => exception.StoredVersion.Should().Be(3));
        MSTestAssertions.That(() => exception.CurrentVersion.Should().Be(1));
        MSTestAssertions.That(() => exception.Message.Should().Contain("version 3"));
    }

    [TestMethod]
    public void ConcurrentExecution_Reports_Key_And_Owner() {
        var exception = new ConcurrentExecutionException("key-1", "owner-1", "busy");

        MSTestAssertions.That(() => exception.IdempotencyKey.Should().Be("key-1"));
        MSTestAssertions.That(() => exception.Owner.Should().Be("owner-1"));
        MSTestAssertions.That(() => exception.Message.Should().Be("busy"));
    }
}
