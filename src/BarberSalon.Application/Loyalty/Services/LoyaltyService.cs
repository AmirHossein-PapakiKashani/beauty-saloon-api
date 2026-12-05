using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.Loyalty.DTOs;
using BarberSalon.Application.Loyalty.Interfaces;
using BarberSalon.Domain.Loyalty.Entities;
using BarberSalon.Domain.Customers.Entities;

namespace BarberSalon.Application.Loyalty.Services;

public sealed class LoyaltyService(
    ILoyaltyRepository loyaltyRepository,
    ICustomerRepository customerRepository,
    IUnitOfWork unitOfWork)
{
    public async Task<List<LoyaltyAccountDto>> GetAllAccountsAsync(CancellationToken ct = default)
    {
        var accounts = await loyaltyRepository.GetAllAccountsAsync(ct);
        var customers = await customerRepository.GetAllAsync(ct);
        var customerMap = customers.ToDictionary(c => c.Id);

        return accounts.Select(a =>
        {
            customerMap.TryGetValue(a.CustomerId, out var customer);
            return new LoyaltyAccountDto(
                a.Id,
                a.CustomerId,
                a.PointsBalance,
                a.LifetimePoints,
                a.Tier,
                a.ReferralCode,
                a.UpdatedAt,
                customer?.FullName,
                customer?.PhoneNumber
            );
        }).ToList();
    }

    public async Task<LoyaltyAccountDto> RedeemPointsAsync(Guid customerId, int points, CancellationToken ct = default)
    {
        var (ownerId, account, customer) = await ResolveAccountAsync(customerId, ct);
        if (account is null)
        {
            account = LoyaltyAccount.Create(ownerId);
            await loyaltyRepository.AddAccountAsync(account, ct);
        }

        if (points <= 0)
        {
            throw new InvalidOperationException("Points to redeem must be greater than zero.");
        }

        if (account.PointsBalance < points)
        {
            throw new InvalidOperationException("Insufficient points balance.");
        }

        account.RedeemPoints(points);
        var transaction = LoyaltyTransaction.Create(ownerId, -points, "redeemed", "کسر امتیاز جهت دریافت پاداش");
        await loyaltyRepository.AddTransactionAsync(transaction, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new LoyaltyAccountDto(
            account.Id,
            account.CustomerId,
            account.PointsBalance,
            account.LifetimePoints,
            account.Tier,
            account.ReferralCode,
            account.UpdatedAt,
            customer?.FullName,
            customer?.PhoneNumber
        );
    }

    public async Task<LoyaltyAccountDto> GetOrCreateAccountAsync(Guid customerId, CancellationToken ct = default)
    {
        var (ownerId, account, customer) = await ResolveAccountAsync(customerId, ct);
        if (account is null)
        {
            account = LoyaltyAccount.Create(ownerId);
            await loyaltyRepository.AddAccountAsync(account, ct);
            await unitOfWork.SaveChangesAsync(ct);
        }

        return new LoyaltyAccountDto(
            account.Id,
            account.CustomerId,
            account.PointsBalance,
            account.LifetimePoints,
            account.Tier,
            account.ReferralCode,
            account.UpdatedAt,
            customer?.FullName,
            customer?.PhoneNumber
        );
    }

    public async Task<List<ReferralDto>> GetReferralsAsync(Guid? customerId = null, CancellationToken ct = default)
    {
        var referrals = await loyaltyRepository.GetReferralsAsync(customerId, ct);
        return referrals.Select(MapReferral).ToList();
    }

    public async Task<ValidateReferralResponse> ValidateReferralCodeAsync(string code, Guid? customerId = null, CancellationToken ct = default)
    {
        var (terms, error) = await CheckReferralCodeAsync(code, customerId, ct);
        return terms is null
            ? new ValidateReferralResponse(false, error!)
            : new ValidateReferralResponse(true, "Referral code is valid.", terms.Name, terms.DiscountPercent);
    }

    public async Task<ReferralDto> ApplyReferralAsync(ApplyReferralRequest req, CancellationToken ct = default)
    {
        var (terms, error) = await CheckReferralCodeAsync(req.Code, req.CustomerId, ct);
        if (terms is null)
        {
            throw new ValidationException(error!);
        }

        string? referredName = null;
        string? referredPhone = null;
        if (req.CustomerId.HasValue)
        {
            var referredCustomer = await customerRepository.GetByIdAsync(req.CustomerId.Value, ct);
            if (referredCustomer != null)
            {
                referredName = referredCustomer.FullName;
                referredPhone = referredCustomer.PhoneNumber;
            }
        }

        var referral = Referral.Create(
            terms.CustomerId,
            terms.Name,
            terms.Code,
            req.CustomerId,
            referredName,
            referredPhone,
            terms.RewardPoints,
            terms.DiscountPercent);

        if (req.CustomerId.HasValue)
        {
            referral.Complete(req.CustomerId.Value, referredName, referredPhone);
        }

        terms.Account?.AddPoints(terms.RewardPoints);
        await loyaltyRepository.AddReferralAsync(referral, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return MapReferral(referral);
    }

    private async Task<(ReferralTerms? Terms, string? Error)> CheckReferralCodeAsync(
        string code,
        Guid? customerId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return (null, "Referral code cannot be empty.");
        }

        var normalized = code.Trim().ToUpperInvariant();
        var account = await loyaltyRepository.GetAccountByReferralCodeAsync(normalized, ct);
        var previousReferral = account is null
            ? await loyaltyRepository.GetReferralByCodeAsync(normalized, ct)
            : null;
        var referrerId = account?.CustomerId ?? previousReferral?.ReferrerCustomerId;
        if (referrerId is null || referrerId == Guid.Empty)
        {
            return (null, "Invalid referral code.");
        }

        if (customerId == referrerId)
        {
            return (null, "You cannot use your own referral code.");
        }

        var name = previousReferral?.ReferrerName
            ?? (await customerRepository.GetByIdAsync(referrerId.Value, ct))?.FullName
            ?? "Member";
        return (new ReferralTerms(normalized, referrerId.Value, name,
            previousReferral?.ReferrerRewardPoints ?? 50,
            previousReferral?.ReferredDiscountPercent ?? 15, account), null);
    }

    private sealed record ReferralTerms(
        string Code, Guid CustomerId, string Name, int RewardPoints, int DiscountPercent, LoyaltyAccount? Account);

    public async Task<List<LoyaltyTransactionDto>> GetTransactionsByCustomerIdAsync(Guid customerId, CancellationToken ct = default)
    {
        var (ownerId, _, _) = await ResolveAccountAsync(customerId, ct);
        var txs = await loyaltyRepository.GetTransactionsByCustomerIdAsync(ownerId, ct);
        return txs.Select(t => new LoyaltyTransactionDto(
            t.Id,
            t.CustomerId,
            t.Points,
            t.Type,
            t.Description,
            t.CreatedAt
        )).ToList();
    }

    public async Task<LoyaltyAccountDto> AdjustPointsAsync(Guid customerId, int points, string reason, CancellationToken ct = default)
    {
        var (ownerId, account, customer) = await ResolveAccountAsync(customerId, ct);
        if (points < 0 && (account is null || points == int.MinValue || !account.RedeemPoints(-points)))
        {
            throw new ValidationException("Insufficient points balance.");
        }
        if (account is null)
        {
            account = LoyaltyAccount.Create(ownerId);
            await loyaltyRepository.AddAccountAsync(account, ct);
        }

        if (points >= 0)
        {
            account.AddPoints(points);
        }

        var tx = LoyaltyTransaction.Create(ownerId, points, "adjusted", string.IsNullOrWhiteSpace(reason) ? "تنظیم دستی امتیاز توسط مدیر" : reason);
        await loyaltyRepository.AddTransactionAsync(tx, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return new LoyaltyAccountDto(
            account.Id,
            account.CustomerId,
            account.PointsBalance,
            account.LifetimePoints,
            account.Tier,
            account.ReferralCode,
            account.UpdatedAt,
            customer?.FullName,
            customer?.PhoneNumber
        );
    }

    /// <summary>Stages the earned points and ledger entry in the appointment's unit of work.</summary>
    public async Task RecordCompletedAppointmentAsync(Guid customerId, Guid appointmentId, CancellationToken ct = default)
    {
        var (ownerId, account, _) = await ResolveAccountAsync(customerId, ct);
        if (account is null)
        {
            account = LoyaltyAccount.Create(ownerId);
            await loyaltyRepository.AddAccountAsync(account, ct);
        }

        const int pointsPerCompletedAppointment = 1;
        account.AddPoints(pointsPerCompletedAppointment);
        var transaction = LoyaltyTransaction.Create(ownerId, pointsPerCompletedAppointment, "earned",
            $"امتیاز نوبت تکمیل‌شده ({appointmentId})");
        await loyaltyRepository.AddTransactionAsync(transaction, ct);
    }

    private async Task<(Guid OwnerId, LoyaltyAccount? Account, Customer? Customer)> ResolveAccountAsync(
        Guid customerId, CancellationToken ct = default)
    {
        var customer = await customerRepository.GetByIdAsync(customerId, ct)
            ?? await customerRepository.GetByUserIdAsync(customerId, ct);
        var ownerId = customer?.Id ?? customerId;
        var account = await loyaltyRepository.GetAccountByCustomerIdAsync(ownerId, ct);
        if (account is null && customer?.UserId is { } userId && userId != ownerId)
        {
            var legacy = await loyaltyRepository.GetAccountByCustomerIdAsync(userId, ct);
            if (legacy != null)
                return (userId, legacy, customer);
        }

        return (ownerId, account, customer);
    }

    private static LoyaltyAccountDto MapAccount(LoyaltyAccount a) =>
        new(a.Id, a.CustomerId, a.PointsBalance, a.LifetimePoints, a.Tier, a.ReferralCode, a.UpdatedAt);

    private static ReferralDto MapReferral(Referral r) =>
        new(r.Id, r.ReferrerCustomerId, r.ReferrerName, r.ReferralCode, r.ReferredCustomerId, r.ReferredName, r.ReferredPhone, r.Status, r.ReferrerRewardPoints, r.ReferredDiscountPercent, r.CompletedAt, r.CreatedAt);
}
