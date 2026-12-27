using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class ConversationMessageConfiguration : IEntityTypeConfiguration<ConversationMessage>
{
    public void Configure(EntityTypeBuilder<ConversationMessage> builder)
    {
        builder.ToTable("Messages", table =>
        {
            table.HasCheckConstraint("CK_Messages_Role", "\"Role\" IN ('User', 'Assistant')");
            table.HasCheckConstraint("CK_Messages_Status", "\"Status\" IN ('Streaming', 'Completed', 'Cancelled', 'Failed')");
        });
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Role).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(m => m.Content).HasColumnType("text").IsRequired();
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20).IsRequired();
        builder.Property(m => m.SequenceNumber).IsRequired();
        builder.Property(m => m.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.HasIndex(m => new { m.ConversationId, m.SequenceNumber }).IsUnique().HasDatabaseName("IX_Messages_ConversationId_SequenceNumber");
    }
}
