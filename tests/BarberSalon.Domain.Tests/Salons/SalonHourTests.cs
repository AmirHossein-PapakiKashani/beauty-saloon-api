using BarberSalon.Domain.Common;
using BarberSalon.Domain.Salons.Entities;
using FluentAssertions;
using Xunit;

namespace BarberSalon.Domain.Tests.Salons;

public class SalonHourTests
{
    [Fact]
    public void Create_WhenOpenDay_ShouldInitializeTimesAndClearClosedFlag()
    {
        var salonId = Guid.NewGuid();
        var hour = SalonHour.Create(
            salonId,
            DayOfWeek.Saturday,
            new TimeOnly(10, 0),
            new TimeOnly(22, 30),
            isClosed: false);

        hour.SalonId.Should().Be(salonId);
        hour.DayOfWeek.Should().Be(DayOfWeek.Saturday);
        hour.OpenTime.Should().Be(new TimeOnly(10, 0));
        hour.CloseTime.Should().Be(new TimeOnly(22, 30));
        hour.IsClosed.Should().BeFalse();
    }

    [Fact]
    public void Create_WhenOpenDayWithInvalidTimes_ShouldThrowDomainException()
    {
        var salonId = Guid.NewGuid();

        var actMissing = () => SalonHour.Create(salonId, DayOfWeek.Monday, null, new TimeOnly(20, 0), isClosed: false);
        var actReversed = () => SalonHour.Create(salonId, DayOfWeek.Monday, new TimeOnly(22, 0), new TimeOnly(10, 0), isClosed: false);

        actMissing.Should().Throw<DomainException>();
        actReversed.Should().Throw<DomainException>();
    }

    [Fact]
    public void Create_WhenClosedDay_ShouldAllowNullTimesAndKeepNote()
    {
        var salonId = Guid.NewGuid();
        var hour = SalonHour.Create(
            salonId,
            DayOfWeek.Friday,
            null,
            null,
            isClosed: true,
            note: "صرفاً نوبت‌های ویژه داماد و VIP");

        hour.IsClosed.Should().BeTrue();
        hour.OpenTime.Should().BeNull();
        hour.CloseTime.Should().BeNull();
        hour.Note.Should().Be("صرفاً نوبت‌های ویژه داماد و VIP");
    }
}
