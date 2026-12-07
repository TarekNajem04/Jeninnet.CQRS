### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|------
CQRS0001 | Usage | Warning | Duplicate handler: two handlers claim the same message; registration order decides
CQRS0002 | Usage | Warning | CancellationToken parameter is never forwarded to the awaited call
CQRS0003 | Usage | Warning | One handler class claims more than one message; split it
CQRS0010 | Migration | Info | MediatR request, handler, notification, behavior, or stream contract detected
CQRS0011 | Migration | Info | MassTransit consumer detected; split transport and application handling
CQRS0012 | Migration | Info | MassTransit state machine detected; map to SagaStateMachine transitions
CQRS0013 | Migration | Info | MassTransit outbox registration detected; review notification outbox and relay
CQRS0014 | Migration | Info | NServiceBus handler detected; split transport and application handling
CQRS0015 | Migration | Info | NServiceBus saga detected; map to SagaStateMachine transitions
CQRS0016 | Migration | Info | NServiceBus startup hook detected; move start/stop work to IHostedService
CQRS0017 | Migration | Info | NServiceBus outbox registration detected; review notification outbox and relay
CQRS0018 | Migration | Info | Rebus handler detected; split transport and application handling
CQRS0019 | Migration | Info | Rebus saga detected; map to SagaStateMachine transitions
CQRS0020 | Migration | Info | Rebus outbox registration detected; review notification outbox and inbox
CQRS0021 | Migration | Info | CAP subscriber detected; move topic binding to a transport handler
CQRS0022 | Migration | Info | CAP registration detected; review transaction behavior, outbox, inbox, and dashboard