//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
namespace Jeninnet.CQRS.Transport.SqlServer.Tests;

[TestClass]
public sealed class SqlTransportOptionValidationTests {
    [TestMethod]
    public void Constructor_Rejects_Missing_ConnectionString() =>
        AssertRejected(new SqlServerTransportOptions { ConnectionString = "" });

    [TestMethod]
    public void Constructor_Rejects_Invalid_SchemaName() =>
        AssertRejected(new SqlServerTransportOptions { ConnectionString = "Server=localhost", SchemaName = "not a schema" });

    [TestMethod]
    public void Constructor_Rejects_Invalid_TableName() =>
        AssertRejected(new SqlServerTransportOptions { ConnectionString = "Server=localhost", TableName = "table;drop" });

    [TestMethod]
    public void Constructor_Rejects_NonPositive_Timeouts() =>
        AssertRejected(new SqlServerTransportOptions { ConnectionString = "Server=localhost", PollInterval = TimeSpan.Zero });

    [TestMethod]
    public void Constructor_Rejects_Invalid_Limits() =>
        AssertRejected(new SqlServerTransportOptions { ConnectionString = "Server=localhost", BatchSize = 0 });

    private static void AssertRejected(SqlServerTransportOptions options) {
        MSTestAssertions.That(() => FluentActions.Invoking(() => _ = new SqlServerTransport(
                Options.Create(options),
                new JsonMessageSerializer(Options.Create(new JsonMessageSerializerOptions())),
                [],
                new TransportNamingConvention("test"),
                new InMemoryDeadLetterStore(Options.Create(new DeadLetterOptions()))))
            .Should().Throw<ArgumentException>());
    }
}
