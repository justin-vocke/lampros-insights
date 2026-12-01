using LamprosInsights.Application.Features.Analytics.Models;

namespace LamprosInsights.Application.Features.Analytics.Abstractions
{
    public interface ISchemaProvider
    {
        Task<DatabaseSchema> GetSchemaAsync(
            CancellationToken cancellationToken = default);
    }
}
