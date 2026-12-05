# Jeninnet CQRS templates

Install the templates from this folder:

```bash
dotnet new install .\templates
```

Then create features:

```bash
dotnet new cqrs-command -n CreateOrder --namespace MyApp.Features
dotnet new cqrs-query -n GetOrder --namespace MyApp.Features
dotnet new cqrs-endpoint -n CreateOrder --namespace MyApp.Features
dotnet new cqrs-saga -n OrderSaga --namespace MyApp.Features
dotnet new cqrs-transport-test -n RabbitMq --namespace MyApp.TransportTests
```

The endpoint template uses `MapCqrsCommand`, so validation runs through the CQRS pipeline and failures are mapped to ProblemDetails by the endpoint helpers.
