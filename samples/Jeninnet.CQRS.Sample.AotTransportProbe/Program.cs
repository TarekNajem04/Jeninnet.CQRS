//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//
using Jeninnet.CQRS.Extensions;
using Jeninnet.CQRS.Sample.AotTransportProbe;
using Jeninnet.CQRS.Serialization;
using Microsoft.Extensions.DependencyInjection;

#if TRANSPORT_HTTP
using Jeninnet.CQRS.Transport.Http.Extensions;
#elif TRANSPORT_RABBITMQ
using Jeninnet.CQRS.Transport.RabbitMq.Extensions;
#elif TRANSPORT_KAFKA
using Jeninnet.CQRS.Transport.Kafka.Extensions;
#elif TRANSPORT_AWS
using Jeninnet.CQRS.Transport.Aws.Extensions;
#elif TRANSPORT_AZURESERVICEBUS
using Jeninnet.CQRS.Transport.AzureServiceBus.Extensions;
#elif TRANSPORT_GOOGLEPUBSUB
using Jeninnet.CQRS.Transport.GooglePubSub.Extensions;
#elif TRANSPORT_GRPC
using Jeninnet.CQRS.Transport.Grpc.Extensions;
#elif TRANSPORT_MQTT
using Jeninnet.CQRS.Transport.Mqtt.Extensions;
#elif TRANSPORT_NATS
using Jeninnet.CQRS.Transport.Nats.Extensions;
#elif TRANSPORT_REDIS
using Jeninnet.CQRS.Transport.Redis.Extensions;
#elif TRANSPORT_SIGNALR
using Jeninnet.CQRS.Transport.SignalR.Extensions;
#endif

var services = new ServiceCollection();
services.AddSingleton<IMessageSerializer, AotProbeSerializer>();

#if TRANSPORT_HTTP
const string transportName = "HTTP";
services.AddCqrsHttpTransport();
#elif TRANSPORT_RABBITMQ
const string transportName = "RABBITMQ";
services.AddCqrsRabbitMq();
#elif TRANSPORT_KAFKA
const string transportName = "KAFKA";
services.AddCqrsKafka();
#elif TRANSPORT_AWS
const string transportName = "AWS";
services.AddCqrsAws();
#elif TRANSPORT_AZURESERVICEBUS
const string transportName = "AZURESERVICEBUS";
services.AddCqrsAzureServiceBus();
#elif TRANSPORT_GOOGLEPUBSUB
const string transportName = "GOOGLEPUBSUB";
services.AddCqrsGooglePubSub();
#elif TRANSPORT_GRPC
const string transportName = "GRPC";
services.AddCqrsGrpcClient();
#elif TRANSPORT_MQTT
const string transportName = "MQTT";
services.AddCqrsMqtt();
#elif TRANSPORT_NATS
const string transportName = "NATS";
services.AddCqrsNats();
#elif TRANSPORT_REDIS
const string transportName = "REDIS";
services.AddCqrsRedis();
#elif TRANSPORT_SIGNALR
const string transportName = "SIGNALR";
services.AddCqrsSignalR();
#else
const string transportName = "INMEMORY";
services.AddCqrsInMemoryTransport();
#endif

await using var provider = services.BuildServiceProvider();
Console.WriteLine($"transport={transportName}");
