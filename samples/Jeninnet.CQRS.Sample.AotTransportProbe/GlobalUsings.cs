//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
global using System.Text.Json;
global using System.Text.Json.Serialization;
global using Jeninnet.CQRS.Extensions;
global using Jeninnet.CQRS.Sample.AotTransportProbe;
global using Jeninnet.CQRS.Serialization;
global using Microsoft.Extensions.DependencyInjection;

#if TRANSPORT_HTTP
global using Jeninnet.CQRS.Transport.Http.Extensions;
#elif TRANSPORT_RABBITMQ
global using Jeninnet.CQRS.Transport.RabbitMq.Extensions;
#elif TRANSPORT_KAFKA
global using Jeninnet.CQRS.Transport.Kafka.Extensions;
#elif TRANSPORT_AWS
global using Jeninnet.CQRS.Transport.Aws.Extensions;
#elif TRANSPORT_AZURESERVICEBUS
global using Jeninnet.CQRS.Transport.AzureServiceBus.Extensions;
#elif TRANSPORT_GOOGLEPUBSUB
global using Jeninnet.CQRS.Transport.GooglePubSub.Extensions;
#elif TRANSPORT_GRPC
global using Jeninnet.CQRS.Transport.Grpc.Extensions;
#elif TRANSPORT_MQTT
global using Jeninnet.CQRS.Transport.Mqtt.Extensions;
#elif TRANSPORT_NATS
global using Jeninnet.CQRS.Transport.Nats.Extensions;
#elif TRANSPORT_REDIS
global using Jeninnet.CQRS.Transport.Redis.Extensions;
#elif TRANSPORT_SIGNALR
global using Jeninnet.CQRS.Transport.SignalR.Extensions;
#endif
