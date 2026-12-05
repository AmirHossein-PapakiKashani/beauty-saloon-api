namespace BarberSalon.Domain.Reminders.Entities;

/// <summary>Persists the delivery state for one reminder cycle.</summary>
public sealed class ReminderDelivery
{
    private ReminderDelivery() { }

    public string Id { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;

    /// <summary>Creates a delivery state for a particular customer, service, and visit.</summary>
    public static ReminderDelivery Create(string id, string status) => new() { Id = id, Status = status };

    /// <summary>Records a new delivery state.</summary>
    public void SetStatus(string status) => Status = status;
}
