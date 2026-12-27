using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearnHubAI.Infrastructure.Persistence.Configurations;

public sealed class UserMemoryConfiguration : IEntityTypeConfiguration<UserMemory>
{
    public void Configure(EntityTypeBuilder<UserMemory> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Content).HasMaxLength(500).IsRequired();
        b.Property(x => x.NormalizedContent).HasMaxLength(500).IsRequired();
        b.Property(x => x.Category).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone");
        b.HasIndex(x => new { x.UserId, x.NormalizedContent }).IsUnique();
        b.HasIndex(x => new { x.UserId, x.IsEnabled, x.UpdatedAt });
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class UserMemorySettingConfiguration : IEntityTypeConfiguration<UserMemorySetting>
{
    public void Configure(EntityTypeBuilder<UserMemorySetting> b)
    {
        b.HasKey(x => x.UserId);
        b.HasOne<AppUser>().WithOne().HasForeignKey<UserMemorySetting>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
