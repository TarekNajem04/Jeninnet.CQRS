//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

namespace Jeninnet.CQRS.Tests;

[TestClass]
public sealed class CqrsTestHarnessTests {
    [TestMethod]
    public async Task InvokeAndWaitAsync_Records_Dispatched_Command() {
        var services = new ServiceCollection();
        services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
        services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
        services.AddSingleton<ICqrsBroker, CqrsBroker>();
        services.AddTransient<ICommandHandler<PingCommand, string>, PingHandler>();
        services.AddCqrsTestHarness();

        await using var harness = await services.BuildCqrsTestHostAsync().ConfigureAwait(false);
        var result = await harness.InvokeAndWaitAsync<PingCommand, string>(new PingCommand("hi")).ConfigureAwait(false);

        MSTestAssertions.That(() => result.Should().Be("hi"));
    }

    public sealed record PingCommand(string Value) : ICommand<string>;

    public sealed class PingHandler : ICommandHandler<PingCommand, string> {
        public Task<string> HandleAsync(PingCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }
}
