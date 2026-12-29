using LamprosInsights.Infrastructure.Messaging;
using LamprosInsights.Infrastructure.Messaging.Diagnostics;
using LamprosInsights.Worker.Consumers;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddLamprosMessaging(
    builder.Configuration,
    x =>
    {
        x.AddConsumer<BrokerPingConsumer>()
            .Endpoint(e => e.Name = DiagnosticsEndpoint.Name);

        // Placeholder consumer until LAM-129 implements real query execution.
        x.AddConsumer<QueryExecutionRequestedConsumer>()
            .Endpoint(e => e.Name = QueryExecutionEndpoint.Name);
    });

var host = builder.Build();
host.Run();
