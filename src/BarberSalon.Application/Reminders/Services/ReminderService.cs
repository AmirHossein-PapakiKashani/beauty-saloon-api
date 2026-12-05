
using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.Booking.Interfaces;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.Reminders.DTOs;
using BarberSalon.Application.Reminders.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Domain.Booking.Enums;
using BarberSalon.Domain.Reminders.Entities;

namespace BarberSalon.Application.Reminders.Services;

public sealed class ReminderService(
    IReminderRepository reminderRepository,
    IUnitOfWork unitOfWork,
    IAppointmentRepository appointmentRepository,
    ICustomerRepository customerRepository,
    ISalonServiceRepository salonServiceRepository,
    IUserRepository userRepository,
    IReminderSender reminderSender)
{

    public async Task<List<DueReminderDto>> GetDueRemindersAsync(CancellationToken ct = default)
    {
        var appointments = await appointmentRepository.GetAllAsync(ct);
        var completedAppointments = appointments
            .Where(a => a.Status == AppointmentStatus.Completed)
            .ToList();

        var profiles = await customerRepository.GetAllAsync(ct);
        var customers = profiles.ToDictionary(c => c.Id, c => (c.Id, c.FullName, c.PhoneNumber));
        foreach (var profile in profiles)
        {
            if (profile.UserId is { } userId)
            {
                customers.TryAdd(userId, customers[profile.Id]);
            }
        }

        foreach (var id in completedAppointments.Select(a => a.CustomerId).Distinct())
        {
            if (!customers.ContainsKey(id) && await userRepository.GetByIdAsync(id, ct) is { IsActive: true } user)
            {
                customers.Add(id, (user.Id, user.FullName, user.PhoneNumber));
            }
        }

        var services = (await salonServiceRepository.GetAllAsync(ct)).ToDictionary(s => s.Id);

        var latestPerCustomerService = completedAppointments
            .Where(a => customers.ContainsKey(a.CustomerId))
            .GroupBy(a => (customers[a.CustomerId].Id, a.SalonServiceId))
            .Select(g => g.OrderByDescending(a => a.TimeSlot.Date).ThenByDescending(a => a.TimeSlot.StartTime).First())
            .ToList();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var dueList = new List<DueReminderDto>();
        var deliveryIds = latestPerCustomerService.Select(a => ReminderId(customers[a.CustomerId].Id, a.SalonServiceId, a.Id)).ToArray();
        var deliveryStatuses = await reminderRepository.GetDeliveryStatusesAsync(deliveryIds, ct);

        foreach (var appt in latestPerCustomerService)
        {
            if (!services.TryGetValue(appt.SalonServiceId, out var service))
            {
                continue;
            }

            var customer = customers[appt.CustomerId];
            var daysSinceVisit = today.DayNumber - appt.TimeSlot.Date.DayNumber;
            if (daysSinceVisit < 0) daysSinceVisit = 0;

            var category = (service.Category ?? "Other").Trim();
            var intervalDays = GetIntervalDays(category);
            var daysUntilDue = intervalDays - daysSinceVisit;

            var urgency = daysUntilDue < 0 ? "overdue" : daysUntilDue <= 3 ? "due" : "soon";
            var reminderId = ReminderId(customer.Id, service.Id, appt.Id);

            var defaultStatus = (urgency == "overdue" || urgency == "due") ? "pending" : "scheduled";
            var finalStatus = deliveryStatuses.GetValueOrDefault(reminderId) ?? defaultStatus;

            var message = $"وقت یادآوری برای {service.Name} فرا رسیده است. آخرین مراجعه {daysSinceVisit} روز قبل بود.";

            dueList.Add(new DueReminderDto(
                Id: reminderId,
                CustomerId: customer.Id,
                CustomerName: customer.FullName,
                CustomerPhone: customer.PhoneNumber,
                ServiceId: service.Id,
                ServiceName: service.Name,
                ServiceCategory: service.Category ?? "Other",
                LastVisitDate: appt.TimeSlot.Date.ToString("yyyy-MM-dd"),
                DaysSinceVisit: daysSinceVisit,
                IntervalDays: intervalDays,
                DaysUntilDue: daysUntilDue,
                Urgency: urgency,
                Status: finalStatus,
                Message: message,
                LastAppointmentId: appt.Id
            ));
        }

        return dueList.OrderByDescending(d => d.DaysSinceVisit).ToList();
    }

    private static int GetIntervalDays(string category) =>
        category.ToLowerInvariant() switch
        {
            var c when c.Contains("مو") || c.Contains("hair") => 28,
            var c when c.Contains("ریش") || c.Contains("beard") => 14,
            var c when c.Contains("رنگ") || c.Contains("color") => 35,
            var c when c.Contains("درمان") || c.Contains("treatment") || c.Contains("کراتین") => 21,
            var c when c.Contains("پوست") || c.Contains("skin") || c.Contains("facial") => 21,
            _ => 30
        };

    private static string ReminderId(Guid customerId, Guid serviceId, Guid visitId)
        => $"rem_{customerId:N}_{serviceId:N}_{visitId:N}";

    /// <summary>Submits a pending reminder and records its delivery state.</summary>
    public async Task<bool> SendReminderAsync(string id, CancellationToken ct = default)
    {
        var reminder = (await GetDueRemindersAsync(ct)).Find(due => due.Id == id);
        if (reminder is not { Status: "pending" or "failed" } || string.IsNullOrWhiteSpace(reminder.CustomerPhone))
            return false;

        var delivery = await reminderRepository.GetDeliveryAsync(id, ct);
        if (delivery is { Status: not "failed" })
            return false;

        // Persist the claim before sending so concurrent workers cannot both submit the message.
        if (delivery is null)
        {
            delivery = ReminderDelivery.Create(id, "sending");
            await reminderRepository.AddDeliveryAsync(delivery, ct);
        }
        else
        {
            delivery.SetStatus("sending");
        }
        await unitOfWork.SaveChangesAsync(ct);

        var sent = await reminderSender.SendAsync(reminder.CustomerPhone, reminder.Message, ct);
        delivery.SetStatus(sent ? "sent" : "failed");
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        return sent;
    }

    /// <summary>Dismisses the current cycle for a known reminder.</summary>
    public async Task<bool> DismissReminderAsync(string id, CancellationToken ct = default)
    {
        if (!(await GetDueRemindersAsync(ct)).Any(due => due.Id == id))
            return false;

        var delivery = await reminderRepository.GetDeliveryAsync(id, ct);
        if (delivery is { Status: "sending" })
            return false;

        if (delivery is null)
            await reminderRepository.AddDeliveryAsync(ReminderDelivery.Create(id, "dismissed"), ct);
        else
            delivery.SetStatus("dismissed");

        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }

    public async Task<List<ReminderRuleDto>> GetRulesAsync(CancellationToken ct = default)
    {
        var rules = await reminderRepository.GetRulesAsync(ct);
        return rules.Select(Map).ToList();
    }

    public async Task<ReminderRuleDto?> GetRuleByIdAsync(Guid id, CancellationToken ct = default)
    {
        var rule = await reminderRepository.GetRuleByIdAsync(id, ct);
        return rule is null ? null : Map(rule);
    }

    public async Task<ReminderRuleDto> CreateRuleAsync(CreateReminderRuleRequest req, CancellationToken ct = default)
    {
        var rule = ReminderRule.Create(req.Name, req.Trigger, req.Channel, req.MessageTemplate);
        await reminderRepository.AddRuleAsync(rule, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return Map(rule);
    }

    public async Task<ReminderRuleDto?> ToggleRuleAsync(Guid id, CancellationToken ct = default)
    {
        var rule = await reminderRepository.GetRuleByIdAsync(id, ct);
        if (rule is null) return null;

        rule.Toggle();
        await unitOfWork.SaveChangesAsync(ct);
        return Map(rule);
    }

    public async Task<bool> DeleteRuleAsync(Guid id, CancellationToken ct = default)
    {
        var rule = await reminderRepository.GetRuleByIdAsync(id, ct);
        if (rule is null) return false;

        reminderRepository.RemoveRule(rule);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }

    private static ReminderRuleDto Map(ReminderRule r) =>
        new(r.Id, r.Name, r.Trigger, r.Channel, r.MessageTemplate, r.IsActive, r.CreatedAt);
}
