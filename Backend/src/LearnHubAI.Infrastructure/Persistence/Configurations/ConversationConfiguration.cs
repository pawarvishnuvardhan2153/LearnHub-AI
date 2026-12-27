using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.ToTable("Conversations");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Title).HasMaxLength(200).IsRequired();
        builder.Property(c => c.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.Property(c => c.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.HasIndex(c => c.UpdatedAt).HasDatabaseName("IX_Conversations_UpdatedAt");
        builder.HasMany(c => c.Messages).WithOne(m => m.Conversation).HasForeignKey(m => m.ConversationId).OnDelete(DeleteBehavior.Cascade);
    }
}
