using System.Text.Json;
using BarberSalon.Domain.Salons.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberSalon.Infrastructure.Persistence.Configurations;

public class SalonConfiguration : IEntityTypeConfiguration<Salon>
{
    public void Configure(EntityTypeBuilder<Salon> builder)
    {
        builder.ToTable("Salons");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Subtitle).HasMaxLength(80);
        builder.Property(s => s.Slug).HasMaxLength(100).IsRequired();
        builder.HasIndex(s => s.Slug).IsUnique();
        builder.Property(s => s.District).HasMaxLength(100);
        builder.Property(s => s.City).HasMaxLength(100).IsRequired();
        builder.Property(s => s.PhoneNumber).HasMaxLength(20).IsRequired();
        builder.Property(s => s.Address).HasMaxLength(300).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(2000);
        builder.Property(s => s.LogoUrl).HasMaxLength(500);
        builder.Property(s => s.CoverImageUrl).HasMaxLength(500);
        builder.Property(s => s.MapUrl).HasMaxLength(500);
        builder.Property(s => s.Badge).HasMaxLength(100);
        builder.Property(s => s.Rating);
        builder.Property(s => s.ReviewCount);
        builder.Property(s => s.ImageUrls)
            .IsRequired(false)
            .HasConversion(
                v => JsonSerializer.Serialize(v ?? new List<string>(), (JsonSerializerOptions?)null),
                v => string.IsNullOrWhiteSpace(v)
                    ? new List<string>()
                    : JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>()
            );
        builder.Property(s => s.Latitude);
        builder.Property(s => s.Longitude);
        builder.Property(s => s.IsActive).IsRequired();
        builder.Property(s => s.CreatedAt).IsRequired();
    }
}
