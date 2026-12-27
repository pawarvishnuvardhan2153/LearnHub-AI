using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pgvector;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class DocumentChunkConfiguration : IEntityTypeConfiguration<DocumentChunk>
{
    public void Configure(EntityTypeBuilder<DocumentChunk> builder)
    {
        builder.ToTable("DocumentChunks");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Content).HasColumnType("text").IsRequired();
        builder.Property(x => x.EmbeddingModel).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").IsRequired();
        var converter = new ValueConverter<float[], Vector>(v => new Vector(v), v => v.ToArray());
        var comparer = new ValueComparer<float[]>(
            (left, right) => left != null && right != null && left.SequenceEqual(right),
            value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
            value => (float[])value.Clone());
        builder.Property(x => x.Embedding).HasConversion(converter, comparer).HasColumnType("vector(384)").IsRequired();
        builder.HasOne<Document>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<DocumentPage>().WithMany().HasForeignKey(x => new { x.DocumentPageId, x.DocumentId })
            .HasPrincipalKey(x => new { x.Id, x.DocumentId }).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.DocumentId, x.GenerationId, x.ChunkIndex }).IsUnique();
        builder.HasIndex(x => new { x.DocumentPageId, x.DocumentId });
    }
}
