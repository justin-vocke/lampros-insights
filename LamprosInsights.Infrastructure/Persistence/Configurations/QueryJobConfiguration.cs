using LamprosInsights.Domain.QueryJobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LamprosInsights.Infrastructure.Persistence.Configurations;

public class QueryJobConfiguration : IEntityTypeConfiguration<QueryJob>
{
    public void Configure(EntityTypeBuilder<QueryJob> builder)
    {
        builder.ToTable("QueryJobs");

        builder.HasKey(j => j.Id);
        builder.Property(j => j.Id).ValueGeneratedNever();

        builder.Property(j => j.Question)
            .IsRequired()
            .HasMaxLength(QueryJob.MaxQuestionLength);

        // Stored as text so rows stay readable and enum reordering cannot change meaning.
        builder.Property(j => j.Status)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(20);

        builder.Property(j => j.CreatedAtUtc).IsRequired();
        builder.Property(j => j.UpdatedAtUtc).IsRequired();
        builder.Property(j => j.StartedAtUtc);
        builder.Property(j => j.CompletedAtUtc);

        builder.Property(j => j.GeneratedSql); // nvarchar(max)
        builder.Property(j => j.RowCount);
        builder.Property(j => j.DurationMs);

        builder.Property(j => j.ErrorCode)
            .HasMaxLength(QueryJob.MaxErrorCodeLength);
    }
}
