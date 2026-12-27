using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class DocumentPageConfiguration : IEntityTypeConfiguration<DocumentPage>
{
    public void Configure(EntityTypeBuilder<DocumentPage> builder)
    {
        builder.ToTable("DocumentPages");
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.Id, x.DocumentId });
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.PageNumber).IsRequired();
        builder.Property(x => x.Content).HasColumnType("text").IsRequired();
        builder.HasIndex(x => new { x.DocumentId, x.PageNumber }).IsUnique();
    }
}
