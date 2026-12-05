using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.Loyalty.DTOs;
using BarberSalon.Application.Loyalty.Interfaces;
using BarberSalon.Application.Loyalty.Services;
using BarberSalon.Domain.Loyalty.Entities;
using FluentAssertions;
using NSubstitute;
using Xunit;

namespace BarberSalon.Application.Tests.Loyalty;

public sealed class ReferralCodeTests
{
    private readonly ILoyaltyRepository _repository = Substitute.For<ILoyaltyRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    [Theory]
    [InlineData(false, "Invalid referral code")]
    [InlineData(true, "own referral code")]
    public async Task ApplyReferralAsync_WithInvalidOrOwnCode_DoesNotSaveReferralOrAwardPoints(
        bool ownCode, string expectedMessage)
    {
        var customerId = Guid.NewGuid();
        var account = LoyaltyAccount.Create(customerId);
        var code = ownCode ? account.ReferralCode : "UNKNOWN";
        if (ownCode)
        {
            _repository.GetAccountByReferralCodeAsync(code, Arg.Any<CancellationToken>()).Returns(account);
        }

        var service = new LoyaltyService(_repository, Substitute.For<ICustomerRepository>(), _unitOfWork);
        var validation = await service.ValidateReferralCodeAsync(code, customerId);
        validation.Valid.Should().BeFalse();

        await FluentActions.Awaiting(() => service.ApplyReferralAsync(new ApplyReferralRequest(code, customerId)))
            .Should().ThrowAsync<ValidationException>().WithMessage($"*{expectedMessage}*");
        account.PointsBalance.Should().Be(0);
        await _repository.DidNotReceive().AddReferralAsync(Arg.Any<Referral>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
