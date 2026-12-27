using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class DocumentIndexStateConfiguration : IEntityTypeConfiguration<DocumentIndexState>
{
    public void Configure(EntityTypeBuilder<DocumentIndexState> builder)
    {
        builder.ToTable("DocumentIndexStates");
        builder.HasKey(x => x.DocumentId);
        builder.Property(x => x.ActiveModel).HasMaxLength(200);
        builder.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").IsRequired();
        builder.HasOne<Document>().WithOne().HasForeignKey<DocumentIndexState>(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
    }
}
