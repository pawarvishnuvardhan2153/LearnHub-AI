using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class WorkflowConfiguration : IEntityTypeConfiguration<Workflow>, IEntityTypeConfiguration<WorkflowStep>
{
    public void Configure(EntityTypeBuilder<Workflow> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.RequestKey).HasMaxLength(100).IsRequired();
        b.Property(x => x.WorkflowType).HasMaxLength(40).IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.ResultJson).HasColumnType("text");
        b.Property(x => x.RequestJson).HasColumnType("text").HasDefaultValue("");
        b.Property(x => x.RequestHash).HasMaxLength(64).HasDefaultValue("");
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.FailureReasonCode).HasMaxLength(50);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.CompletedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.LeaseUntil).HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasIndex(x => new { x.UserId, x.RequestKey }).IsUnique();
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.SetNull);
        b.HasMany(x => x.Steps).WithOne().HasForeignKey(x => x.WorkflowId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Checkpoints).WithOne().HasForeignKey(x => x.WorkflowId).OnDelete(DeleteBehavior.Cascade);
    }
    public void Configure(EntityTypeBuilder<WorkflowStep> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.StepName).HasMaxLength(60).IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.WorkflowId, x.StepNumber }).IsUnique();
    }
}
