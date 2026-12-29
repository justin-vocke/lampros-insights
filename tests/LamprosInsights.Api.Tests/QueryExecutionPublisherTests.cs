using LamprosInsights.Application.Features.Analytics.Abstractions;
using LamprosInsights.Contracts.QueryExecution;
using MassTransit;
using MassTransit.Testing;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LamprosInsights.Api.Tests;

public class QueryExecutionPublisherTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static WebApplicationFactoryHolder CreateFactory() => new(new ApiFactory());

    private sealed class WebApplicationFactoryHolder(ApiFactory inner) : IDisposable
    {
        public Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> Factory { get; } =
            inner.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
                s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FakeTimeProvider(FixedNow)))));

        public void Dispose()
        {
            Factory.Dispose();
            inner.Dispose();
        }
    }

    [Fact]
    public async Task Publish_PublishesRequestedMessage_WithCorrelationIdAndFakeClock()
    {
        using var holder = CreateFactory();
        var harness = holder.Factory.Services.GetRequiredService<ITestHarness>();
        await harness.Start();

        var jobId = Guid.NewGuid();
        using (var scope = holder.Factory.Services.CreateScope())
        {
            var publisher = scope.ServiceProvider.GetRequiredService<IQueryExecutionPublisher>();
            await publisher.PublishQueryExecutionRequestedAsync(jobId, "How many orders last month?");
        }

        Assert.True(await harness.Published.Any<QueryExecutionRequested>(
            x => x.Context.Message.JobId == jobId));

        var published = harness.Published.Select<QueryExecutionRequested>(x => x.Context.Message.JobId == jobId).Single();
        Assert.Equal("How many orders last month?", published.Context.Message.Question);
        Assert.Equal(FixedNow, published.Context.Message.RequestedAtUtc);
        Assert.Equal(jobId, published.Context.CorrelationId);
    }

    [Fact]
    public async Task Publish_EmptyJobId_Throws()
    {
        using var holder = CreateFactory();
        using var scope = holder.Factory.Services.CreateScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IQueryExecutionPublisher>();

        await Assert.ThrowsAsync<ArgumentException>(
            () => publisher.PublishQueryExecutionRequestedAsync(Guid.Empty, "question"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Publish_BlankQuestion_Throws(string? question)
    {
        using var holder = CreateFactory();
        using var scope = holder.Factory.Services.CreateScope();
        var publisher = scope.ServiceProvider.GetRequiredService<IQueryExecutionPublisher>();

        await Assert.ThrowsAsync<ArgumentException>(
            () => publisher.PublishQueryExecutionRequestedAsync(Guid.NewGuid(), question!));
    }
}
