//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

using System.Text.Json;
using Jeninnet.CQRS;
using Jeninnet.CQRS.DeadLetters;
using Jeninnet.CQRS.DeferredDelivery;
using Jeninnet.CQRS.Extensions;
using Jeninnet.CQRS.Interfaces;
using Jeninnet.CQRS.Sample.DevHost;
using Jeninnet.CQRS.Testing;
using Jeninnet.CQRS.Transports;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://127.0.0.1:5088");

builder.Services.AddSingleton<MutableTimeProvider>();
builder.Services.AddSingleton<TimeProvider>(static sp => sp.GetRequiredService<MutableTimeProvider>());
builder.Services.AddSingleton<ICommandDispatcher, CommandDispatcher>();
builder.Services.AddSingleton<IQueryDispatcher, QueryDispatcher>();
builder.Services.AddSingleton<ICqrsBroker, CqrsBroker>();
builder.Services.AddTransient<ICommandHandler<EchoCommand, string>, EchoHandler>();
builder.Services.AddCqrsTestHarness();
builder.Services.AddCqrsDeferredDelivery();

var app = builder.Build();

var transport = app.Services.GetRequiredService<InMemoryTransport>();
await transport.StartAsync().ConfigureAwait(false);

app.MapGet("/", () => Results.Content(InspectorPage.Html, "text/html"));

app.MapGet("/api/inspect", async (ICqrsTestHarness harness, IDeadLetterStore deadLetters, MutableTimeProvider clock) => {
    var dead = await deadLetters.ListAsync().ConfigureAwait(false);
    return Results.Json(new {
        now = clock.GetUtcNow(),
        sent = harness.Sent.Select(Describe),
        published = harness.Published.Select(Describe),
        consumed = harness.Consumed.Select(Describe),
        scheduled = harness.Scheduled.Select(Describe),
        sagas = harness.Sagas.Select(Describe),
        deadLetters = dead.Select(entry => new {
            key = entry.Key,
            messageType = entry.CommandType,
            attempts = entry.Attempts,
            lastError = entry.LastErrorType,
            failedAt = entry.LastFailedAtUtc,
        }),
    });
});

app.MapPost("/api/commands/echo", async (EchoCommand command, ICqrsTestHarness harness) => {
    var result = await harness.InvokeAndWaitAsync<EchoCommand, string>(command).ConfigureAwait(false);
    return Results.Ok(new { result });
});

app.MapPost("/api/dead-letters/{key}/replay", async (string key, IDeferredDispatcher dispatcher) => {
    var replayed = await dispatcher.ReplayAsync(key).ConfigureAwait(false);
    return Results.Ok(new { key, replayed });
});

app.MapGet("/api/time", (MutableTimeProvider clock) => Results.Ok(new { now = clock.GetUtcNow() }));

app.MapPost("/api/time/advance", (int seconds, MutableTimeProvider clock) => {
    clock.Advance(TimeSpan.FromSeconds(seconds));
    return Results.Ok(new { now = clock.GetUtcNow() });
});

await app.RunAsync().ConfigureAwait(false);

static object Describe(Jeninnet.CQRS.Testing.HarnessMessageRecord record) => new {
    type = record.MessageType.Name,
    message = record.Message.ToString(),
    timestamp = record.Timestamp,
    envelope = record.Envelope?.MessageId,
};

namespace Jeninnet.CQRS.Sample.DevHost {
    public sealed record EchoCommand(string Value) : ICommand<string>;

    public sealed class EchoHandler : ICommandHandler<EchoCommand, string> {
        public Task<string> HandleAsync(EchoCommand command, CancellationToken cancellationToken) => Task.FromResult(command.Value);
    }

    public sealed class MutableTimeProvider : TimeProvider {
        private DateTimeOffset _now = DateTimeOffset.UtcNow;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan delta) => _now += delta;
    }

    public static class InspectorPage {
        public const string Html = """
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>Jeninnet CQRS Dev Host</title>
              <style>
                body { font-family: system-ui, sans-serif; margin: 2rem; color: #222; }
                h1 { margin-bottom: 0.25rem; }
                .muted { color: #666; }
                table { border-collapse: collapse; width: 100%; margin-top: 1rem; }
                th, td { border-bottom: 1px solid #ddd; padding: 0.4rem; text-align: left; vertical-align: top; }
                button { padding: 0.4rem 0.7rem; margin-right: 0.4rem; }
                input { padding: 0.4rem; width: 18rem; }
                .panel { margin-top: 1.5rem; }
              </style>
            </head>
            <body>
              <h1>Jeninnet CQRS Dev Host</h1>
              <p class="muted">Loopback only. In-memory transport; state is process-local.</p>
              <div class="panel">
                <input id="command" value="hello" />
                <button onclick="send()">Send EchoCommand</button>
                <button onclick="advance()">Advance 30s</button>
                <span id="now" class="muted"></span>
              </div>
              <div class="panel">
                <h2>Messages</h2>
                <table>
                  <thead><tr><th>Kind</th><th>Type</th><th>Message</th><th>Time</th></tr></thead>
                  <tbody id="messages"></tbody>
                </table>
              </div>
              <div class="panel">
                <h2>Dead letters</h2>
                <table>
                  <thead><tr><th>Key</th><th>Type</th><th>Attempts</th><th>Error</th><th></th></tr></thead>
                  <tbody id="dead"></tbody>
                </table>
              </div>
              <script>
                async function send() {
                  await fetch('/api/commands/echo', {
                    method: 'POST',
                    headers: { 'content-type': 'application/json' },
                    body: JSON.stringify({ value: document.getElementById('command').value })
                  });
                  await refresh();
                }
                async function advance() {
                  await fetch('/api/time/advance?seconds=30', { method: 'POST' });
                  await refresh();
                }
                async function replay(key) {
                  await fetch('/api/dead-letters/' + encodeURIComponent(key) + '/replay', { method: 'POST' });
                  await refresh();
                }
                async function refresh() {
                  const data = await (await fetch('/api/inspect')).json();
                  document.getElementById('now').textContent = data.now;
                  const rows = [];
                  for (const kind of ['consumed', 'sent', 'published', 'scheduled', 'sagas']) {
                    for (const item of data[kind]) {
                      rows.push('<tr><td>' + kind + '</td><td>' + item.type + '</td><td>' + item.message + '</td><td>' + item.timestamp + '</td></tr>');
                    }
                  }
                  document.getElementById('messages').innerHTML = rows.join('');
                  document.getElementById('dead').innerHTML = data.deadLetters.map(item =>
                    '<tr><td>' + item.key + '</td><td>' + item.messageType + '</td><td>' + item.attempts + '</td><td>' + (item.lastError || '') + '</td>' +
                    '<td><button onclick="replay(\\'' + item.key + '\\')">Replay</button></td></tr>').join('');
                }
                refresh();
                setInterval(refresh, 2000);
              </script>
            </body>
            </html>
            """;
    }
}
