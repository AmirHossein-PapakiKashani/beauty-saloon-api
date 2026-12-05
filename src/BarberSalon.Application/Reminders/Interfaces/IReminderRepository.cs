using BarberSalon.Domain.Reminders.Entities;

namespace BarberSalon.Application.Reminders.Interfaces;

public interface IReminderRepository
{
    /// <summary>Loads delivery statuses for the current reminder cycles.</summary>
    Task<Dictionary<string, string>> GetDeliveryStatusesAsync(string[] ids, CancellationToken ct = default);
    /// <summary>Loads a delivery for a status update.</summary>
    Task<ReminderDelivery?> GetDeliveryAsync(string id, CancellationToken ct = default);
    /// <summary>Records a delivery for a reminder cycle.</summary>
    Task AddDeliveryAsync(ReminderDelivery delivery, CancellationToken ct = default);

    Task<List<ReminderRule>> GetRulesAsync(CancellationToken ct = default);
    Task<ReminderRule?> GetRuleByIdAsync(Guid id, CancellationToken ct = default);
    Task AddRuleAsync(ReminderRule rule, CancellationToken ct = default);
    void RemoveRule(ReminderRule rule);
}
