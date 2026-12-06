using BarberSalon.Domain.Salons.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BarberSalon.Infrastructure.Persistence.Configurations;

public class SalonHourConfiguration : IEntityTypeConfiguration<SalonHour>
{
    public void Configure(EntityTypeBuilder<SalonHour> builder)
    {
        builder.ToTable("SalonHours");
        builder.HasKey(h => h.Id);
        builder.Property(h => h.SalonId).IsRequired();
        builder.Property(h => h.DayOfWeek)
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();
        builder.Property(h => h.OpenTime);
        builder.Property(h => h.CloseTime);
        builder.Property(h => h.IsClosed).IsRequired();
        builder.Property(h => h.Note).HasMaxLength(200);
        builder.HasIndex(h => new { h.SalonId, h.DayOfWeek }).IsUnique();
    }
}
