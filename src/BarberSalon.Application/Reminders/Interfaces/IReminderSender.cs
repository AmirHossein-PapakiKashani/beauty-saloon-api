namespace BarberSalon.Application.Reminders.Interfaces;

/// <summary>Submits a due reminder to the SMS gateway.</summary>
public interface IReminderSender
{
    /// <summary>Returns whether the gateway accepted the message.</summary>
    Task<bool> SendAsync(string phone, string message, CancellationToken cancellationToken = default);
}
