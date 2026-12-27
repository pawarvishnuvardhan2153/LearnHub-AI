using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class EvaluationCaseConfiguration : IEntityTypeConfiguration<EvaluationCase>
{
    public void Configure(EntityTypeBuilder<EvaluationCase> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120).IsRequired();
        b.Property(x => x.Question).HasMaxLength(1000).IsRequired();
        b.Property(x => x.ExpectedAnswer).HasMaxLength(2000).IsRequired();
        b.Property(x => x.EvaluationType).HasMaxLength(20).IsRequired();
        b.Property(x => x.DocumentIdsJson).HasColumnType("text").IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
public sealed class EvaluationRunConfiguration : IEntityTypeConfiguration<EvaluationRun>
{
    public void Configure(EntityTypeBuilder<EvaluationRun> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.ConfigurationJson).HasColumnType("text").IsRequired();
        b.Property(x => x.SummaryJson).HasColumnType("text");
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.CompletedAt).HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Results).WithOne().HasForeignKey(x => x.EvaluationRunId).OnDelete(DeleteBehavior.Cascade);
    }
}
public sealed class EvaluationResultConfiguration : IEntityTypeConfiguration<EvaluationResult>
{
    public void Configure(EntityTypeBuilder<EvaluationResult> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.CaseSnapshotJson).HasColumnType("text").IsRequired();
        b.Property(x => x.SafeFailureReason).HasMaxLength(80);
        b.Property(x => x.JudgeJustification).HasMaxLength(300);
        b.Property(x => x.CandidateAnswer).HasColumnType("text");
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
        b.HasIndex(x => x.EvaluationRunId);
        b.HasOne<EvaluationCase>().WithMany().HasForeignKey(x => x.EvaluationCaseId).OnDelete(DeleteBehavior.SetNull);
    }
}
