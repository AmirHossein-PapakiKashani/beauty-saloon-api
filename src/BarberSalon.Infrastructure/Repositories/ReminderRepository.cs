using BarberSalon.Application.Reminders.Interfaces;
using BarberSalon.Domain.Reminders.Entities;
using BarberSalon.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace BarberSalon.Infrastructure.Repositories;

public sealed class ReminderRepository(AppDbContext context) : IReminderRepository
{
    /// <inheritdoc/>
    public Task<Dictionary<string, string>> GetDeliveryStatusesAsync(string[] ids, CancellationToken ct = default)
        => context.ReminderDeliveries.AsNoTracking().Where(delivery => ids.Contains(delivery.Id))
            .ToDictionaryAsync(delivery => delivery.Id, delivery => delivery.Status, ct);

    /// <inheritdoc/>
    public Task<ReminderDelivery?> GetDeliveryAsync(string id, CancellationToken ct = default)
        => context.ReminderDeliveries.SingleOrDefaultAsync(delivery => delivery.Id == id, ct);

    /// <inheritdoc/>
    public async Task AddDeliveryAsync(ReminderDelivery delivery, CancellationToken ct = default)
        => await context.ReminderDeliveries.AddAsync(delivery, ct);

    public async Task<List<ReminderRule>> GetRulesAsync(CancellationToken ct = default)
    {
        return await context.ReminderRules.OrderBy(r => r.CreatedAt).ToListAsync(ct);
    }

    public async Task<ReminderRule?> GetRuleByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.ReminderRules.FirstOrDefaultAsync(r => r.Id == id, ct);
    }

    public async Task AddRuleAsync(ReminderRule rule, CancellationToken ct = default)
    {
        await context.ReminderRules.AddAsync(rule, ct);
    }

    public void RemoveRule(ReminderRule rule)
    {
        context.ReminderRules.Remove(rule);
    }
}
