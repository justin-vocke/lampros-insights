using LamprosInsights.Infrastructure.Messaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LamprosInsights.Worker.Tests;

public class RabbitMqOptionsValidationTests
{
    private const string SecretValue = "super-secret-value-123";

    private static ServiceProvider Build(Dictionary<string, string?> settings) =>
        new ServiceCollection()
            .AddLogging()
            .AddLamprosMessaging(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .BuildServiceProvider();

    private static Dictionary<string, string?> Valid() => new()
    {
        ["RabbitMq:Host"] = "localhost",
        ["RabbitMq:Username"] = "some-user",
        ["RabbitMq:Password"] = SecretValue
    };

    [Fact]
    public void ValidSettings_PassStartupValidation_WithDefaults()
    {
        using var provider = Build(Valid());

        provider.GetRequiredService<IStartupValidator>().Validate();

        var options = provider.GetRequiredService<IOptions<RabbitMqOptions>>().Value;
        Assert.Equal(5672, options.Port);
        Assert.Equal("/", options.VirtualHost);
    }

    [Theory]
    [InlineData("Host")]
    [InlineData("Username")]
    [InlineData("Password")]
    public void MissingRequiredSetting_FailsStartup_NamingTheSetting_WithoutLeakingValues(string name)
    {
        var settings = Valid();
        settings[$"RabbitMq:{name}"] = "";
        using var provider = Build(settings);

        var ex = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains($"RabbitMq:{name}", ex.Message);
        Assert.DoesNotContain(SecretValue, ex.Message);
    }
}
