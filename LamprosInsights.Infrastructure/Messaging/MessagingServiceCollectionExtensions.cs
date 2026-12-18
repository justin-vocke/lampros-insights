using MassTransit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LamprosInsights.Infrastructure.Messaging;

public static class MessagingServiceCollectionExtensions
{
    /// <summary>Tag on the bus health check. Deliberately not "ready": broker outages must not fail API readiness.</summary>
    public const string BrokerHealthTag = "broker";

    /// <summary>
    /// Registers MassTransit over RabbitMQ. Hosts that consume messages pass
    /// <paramref name="configureConsumers"/>; publish-only hosts omit it.
    /// </summary>
    public static IServiceCollection AddLamprosMessaging(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<IBusRegistrationConfigurator>? configureConsumers = null)
    {
        // Validated when the host starts (not at Build time) so design-time tooling still works.
        // Messages name the setting only, never its value.
        services.AddOptions<RabbitMqOptions>()
            .Bind(configuration.GetSection(RabbitMqOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.Host), "RabbitMq:Host must be configured.")
            .Validate(o => o.Port is > 0 and <= 65535, "RabbitMq:Port must be between 1 and 65535.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.VirtualHost), "RabbitMq:VirtualHost must be configured.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Username), "RabbitMq:Username must be configured.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Password), "RabbitMq:Password must be configured.")
            .ValidateOnStart();

        services.AddMassTransit(x =>
        {
            configureConsumers?.Invoke(x);

            // MassTransit tags its bus health check "ready" by default; replace that so a broker
            // outage never fails API readiness (which is database-only).
            x.ConfigureHealthCheckOptions(options =>
            {
                options.Tags.Clear();
                options.Tags.Add(BrokerHealthTag);
            });

            x.UsingRabbitMq((context, cfg) =>
            {
                var options = context.GetRequiredService<IOptions<RabbitMqOptions>>().Value;

                cfg.Host(options.Host, (ushort)options.Port, options.VirtualHost, h =>
                {
                    h.Username(options.Username!);
                    h.Password(options.Password!);
                });

                cfg.ConfigureEndpoints(context);
            });
        });

        return services;
    }
}
