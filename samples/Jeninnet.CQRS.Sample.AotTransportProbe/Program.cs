//
// Copyright (c) Jeninnet.
// Part of the Jeninnet Platform.
// Solution Repository: https://github.com/TarekNajem04/Jeninnet.CQRS
// Licensed under the MIT License.
//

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
