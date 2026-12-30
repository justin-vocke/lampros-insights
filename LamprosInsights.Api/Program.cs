using LamprosInsights.Api.ErrorHandling;
using LamprosInsights.Application.Features.Analytics.Abstractions;
using LamprosInsights.Application.Features.Analytics.Prompts;
using LamprosInsights.Application.Features.Analytics.Services;
using LamprosInsights.Application.Features.Analytics.Validation;
using LamprosInsights.Application.Features.QueryJobs.Abstractions;
using LamprosInsights.Application.Features.QueryJobs.Services;
using LamprosInsights.Infrastructure.AI.OpenAI;
using LamprosInsights.Infrastructure.Messaging;
using LamprosInsights.Infrastructure.Persistence;
using LamprosInsights.Infrastructure.Persistence.Health;
using LamprosInsights.Infrastructure.Persistence.QueryJobs;
using LamprosInsights.Infrastructure.Persistence.Schema;
using LamprosInsights.Infrastructure.Persistence.SqlExecution;
using LamprosInsights.Infrastructure.Persistence.SqlValidation;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<AnalyticsDbContext>(
    options =>
    {
        options.UseSqlServer(
            builder.Configuration.GetConnectionString(
                ConnectionStringNames.JobStore));
    });
// Required settings are validated when the host starts (not at Build time), so
// design-time tooling such as `dotnet ef` can still build the host. Messages name the
// setting only, never its value.
builder.Services.AddOptions<OpenAIOptions>()
    .Bind(builder.Configuration.GetSection(OpenAIOptions.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.ApiKey), "OpenAI:ApiKey must be configured.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Model), "OpenAI:Model must be configured.")
    .ValidateOnStart();

builder.Services.AddOptions<AnalyticsConnectionStringOptions>()
    .Configure(o => o.AnalyticsReadOnly =
        builder.Configuration.GetConnectionString(ConnectionStringNames.AnalyticsReadOnly))
    .Validate(
        o => !string.IsNullOrWhiteSpace(o.AnalyticsReadOnly),
        "ConnectionStrings:AnalyticsReadOnly must be configured.")
    .ValidateOnStart();

// EF Core runs as the least-privilege app principal (lampros_app, ADR 0006), never the owner.
// `dotnet ef` uses AnalyticsDbContextDesignTimeFactory with DefaultConnection instead.
builder.Services.AddOptions<JobStoreConnectionStringOptions>()
    .Configure(o => o.JobStore =
        builder.Configuration.GetConnectionString(ConnectionStringNames.JobStore))
    .Validate(
        o => !string.IsNullOrWhiteSpace(o.JobStore),
        "ConnectionStrings:JobStore must be configured.")
    .ValidateOnStart();

builder.Services.AddHealthChecks()
    .AddCheck<SqlServerReadinessCheck>("database", tags: ["ready"]);

// Publish-only for now (no consumers). The bus health check is tagged "broker", not "ready",
// so /health/ready stays database-only and the API keeps serving during a broker outage.
builder.Services.AddLamprosMessaging(builder.Configuration);

// No endpoint calls the publisher yet; LAM-129 wires it into the asynchronous query flow.
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<
    IQueryExecutionPublisher,
    MassTransitQueryExecutionPublisher>();

builder.Services.AddOptions<QueryExecutionOptions>()
    .Bind(builder.Configuration.GetSection(QueryExecutionOptions.SectionName))
    .Validate(o => o.MaxRows > 0 && o.CommandTimeoutSeconds > 0, "QueryExecution:MaxRows and QueryExecution:CommandTimeoutSeconds must be greater than 0.")
    .ValidateOnStart();

builder.Services.AddScoped<
    ISchemaProvider,
    SqlServerSchemaProvider>();

builder.Services.AddScoped<
    ISqlValidator,
    SqlServerSqlValidator>();

builder.Services.AddScoped<
    ISqlExecutor,
    SqlServerSqlExecutor>();

builder.Services.AddScoped<
    IQueryJobStore,
    EfQueryJobStore>();

builder.Services.AddScoped<
    IQueryJobService,
    QueryJobService>();

builder.Services.AddScoped<AnalyticsPromptBuilder>();

builder.Services.AddScoped<
    IAnalyticsService,
    AnalyticsService>();

builder.Services.AddScoped<
    IAIProvider,
    OpenAIProvider>();
var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

// Liveness runs no checks; readiness runs the database check only. Anonymous, plain status text.
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = r => r.Tags.Contains("ready") });

app.Run();

/// <summary>Holds the read-only connection string solely so it can be validated at startup.</summary>
internal sealed class AnalyticsConnectionStringOptions
{
    public string? AnalyticsReadOnly { get; set; }
}

/// <summary>Holds the job store connection string solely so it can be validated at startup.</summary>
internal sealed class JobStoreConnectionStringOptions
{
    public string? JobStore { get; set; }
}

// Exposed for WebApplicationFactory in integration tests.
public partial class Program { }
