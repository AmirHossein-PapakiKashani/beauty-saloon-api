using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Application.Waitlist.DTOs;
using BarberSalon.Application.Waitlist.Interfaces;
using BarberSalon.Domain.Waitlist.Entities;

namespace BarberSalon.Application.Waitlist.Services;

public sealed class WaitlistService(
    IWaitlistRepository waitlistRepository,
    IUnitOfWork unitOfWork,
    ICustomerRepository customerRepository,
    IStaffRepository staffRepository,
    ISalonServiceRepository salonServiceRepository,
    IUserRepository userRepository)
{
    public async Task<List<WaitlistEntryDto>> GetAllAsync(
        string? status = null,
        Guid? staffId = null,
        string? date = null,
        CancellationToken ct = default)
    {
        var list = await waitlistRepository.GetAllAsync(status, staffId, date?.Trim(), ct);
        return MapWithWaitingPositions(list)
            .OrderBy(entry => entry.QueuePosition)
            .ThenBy(entry => entry.CreatedAt, StringComparer.Ordinal)
            .ThenBy(entry => entry.Id)
            .ToList();
    }

    public async Task<WaitlistEntryDto> JoinAsync(JoinWaitlistRequest req, CancellationToken ct = default)
    {
        var customerName = req.CustomerName;
        var customerPhone = req.CustomerPhone;
        if (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(customerPhone))
        {
            var customer = await customerRepository.GetByIdAsync(req.CustomerId, ct);
            if (customer is not null)
            {
                customerName ??= customer.FullName;
                customerPhone ??= customer.PhoneNumber;
            }
            else
            {
                var user = await userRepository.GetByIdAsync(req.CustomerId, ct);
                if (user is not null)
                {
                    customerName ??= user.FullName;
                    customerPhone ??= user.PhoneNumber;
                }
            }
        }

        var staffName = req.StaffName;
        if (string.IsNullOrWhiteSpace(staffName))
        {
            var staff = await staffRepository.GetByIdAsync(req.StaffId, ct);
            staffName = staff?.FullName ?? "";
        }

        var serviceName = req.ServiceName;
        if (string.IsNullOrWhiteSpace(serviceName))
        {
            var service = await salonServiceRepository.GetByIdAsync(req.ServiceId, ct);
            serviceName = service?.Name ?? "";
        }

        var entry = WaitlistEntry.Create(
            req.CustomerId,
            customerName ?? "مشتری گرامی",
            customerPhone ?? "",
            req.StaffId,
            staffName,
            req.ServiceId,
            serviceName,
            req.Date,
            req.Time);

        await waitlistRepository.AddAsync(entry, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return Map(entry, await GetWaitingPositionAsync(entry, ct));
    }

    public async Task<WaitlistEntryDto?> NotifyAsync(Guid id, CancellationToken ct = default)
    {
        var entry = await waitlistRepository.GetByIdAsync(id, ct);
        if (entry is null) return null;

        if (entry.Status == "waiting")
        {
            entry.SetQueuePosition(await GetWaitingPositionAsync(entry, ct));
        }

        entry.Notify();
        await unitOfWork.SaveChangesAsync(ct);

        return Map(entry);
    }

    public async Task<bool> CancelAsync(Guid id, CancellationToken ct = default)
    {
        var entry = await waitlistRepository.GetByIdAsync(id, ct);
        if (entry is null) return false;

        waitlistRepository.Remove(entry);
        await unitOfWork.SaveChangesAsync(ct);
        return true;
    }

    public async Task<WaitlistEntryDto?> ClaimAsync(Guid id, CancellationToken ct = default)
    {
        var entry = await waitlistRepository.GetByIdAsync(id, ct);
        if (entry is null) return null;

        if (entry.Status == "waiting")
        {
            entry.SetQueuePosition(await GetWaitingPositionAsync(entry, ct));
        }

        entry.Claim();
        await unitOfWork.SaveChangesAsync(ct);

        return Map(entry);
    }

    public async Task<List<WaitlistEntryDto>> GetCustomerNotificationsAsync(Guid customerId, CancellationToken ct = default)
    {
        var all = await waitlistRepository.GetAllAsync(null, null, null, ct);
        return MapWithWaitingPositions(all)
            .Where(e => e.CustomerId == customerId)
            .OrderByDescending(e => e.CreatedAt, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<int> GetWaitingPositionAsync(WaitlistEntry entry, CancellationToken ct = default)
    {
        var waiting = await waitlistRepository.GetWaitingForSlotAsync(entry.StaffId, entry.Date, entry.Time, ct);
        return OrderByArrival(waiting).TakeWhile(w => w.Id != entry.Id).Count() + 1;
    }

    private static IOrderedEnumerable<WaitlistEntry> OrderByArrival(IEnumerable<WaitlistEntry> entries)
        => entries.OrderBy(entry => entry.CreatedAt).ThenBy(entry => entry.Id);

    private static IEnumerable<WaitlistEntryDto> MapWithWaitingPositions(List<WaitlistEntry> entries)
    {
        var positions = entries.Where(entry => entry.Status == "waiting")
            .GroupBy(entry => (entry.StaffId, entry.Date, entry.Time))
            .SelectMany(group => OrderByArrival(group).Select((entry, index) => (entry.Id, Position: index + 1)))
            .ToDictionary(entry => entry.Id, entry => entry.Position);

        return entries.Select(entry => Map(entry, positions.GetValueOrDefault(entry.Id, entry.QueuePosition)));
    }

    private static WaitlistEntryDto Map(WaitlistEntry w, int? queuePosition = null) => new(
        w.Id,
        w.CustomerId,
        w.CustomerName,
        w.CustomerPhone,
        w.StaffId,
        w.StaffName,
        w.ServiceId,
        w.ServiceName,
        w.Date,
        w.Time,
        w.Status,
        queuePosition ?? w.QueuePosition,
        w.NotifiedAt?.ToString("O"),
        w.CreatedAt.ToString("O"),
        w.UpdatedAt.ToString("O"));
}
