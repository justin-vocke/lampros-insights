using LamprosInsights.Application.Features.Analytics.Dtos;
using LamprosInsights.Application.Features.Analytics.Models;

namespace LamprosInsights.Application.Features.Analytics.Validation
{
    public interface ISqlValidator
    {
        SqlValidationResult Validate(string sql, DatabaseSchema schema);
    }
}
