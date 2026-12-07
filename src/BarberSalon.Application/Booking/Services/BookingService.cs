using System.Globalization;
using System.Text.Json;
using BarberSalon.Application.Customers.Interfaces;
using BarberSalon.Application.Loyalty.Services;
using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.Booking.DTOs;
using BarberSalon.Application.Booking.Interfaces;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Reviews.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Booking.Entities;
using BarberSalon.Domain.Booking.Enums;
using BarberSalon.Domain.Booking.ValueObjects;
using BarberSalon.Domain.Common;
using BarberSalon.Domain.SalonServices.Entities;
using BarberSalon.Domain.Staff.Entities;

namespace BarberSalon.Application.Booking.Services;

/// <summary>
/// Application service managing booking use cases, appointment scheduling, and time slot availability.
/// </summary>
public sealed class BookingService
{
    private static readonly TimeOnly OperatingStart = new(9, 0);
    private static readonly TimeOnly OperatingEnd = new(18, 0);
    private static readonly TimeOnly OperatingClosing = OperatingEnd.AddMinutes(SlotIntervalMinutes);
    private const int SlotIntervalMinutes = 30;

    private readonly IAppointmentRepository _appointmentRepository;
    private readonly IStaffRepository _staffRepository;
    private readonly ISalonServiceRepository _salonServiceRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;
    private readonly IStaffLeaveRequestRepository? _leaveRequestRepository;
    private readonly ICustomerRepository? _customerRepository;
    private readonly LoyaltyService? _loyaltyService;
    private readonly IReviewRepository? _reviewRepository;

    /// <summary>
    /// Initializes a new instance of <see cref="BookingService"/> with all required dependencies.
    /// </summary>
    /// <param name="appointmentRepository">Repository for appointment entities.</param>
    /// <param name="staffRepository">Repository for staff member entities.</param>
    /// <param name="salonServiceRepository">Repository for salon service entities.</param>
    /// <param name="userRepository">Repository for user/customer identities.</param>
    /// <param name="unitOfWork">Unit of work for persistence.</param>
    /// <param name="clock">Time provider abstraction.</param>
    /// <param name="leaveRequestRepository">Optional repository for staff leave requests.</param>
    public BookingService(
        IAppointmentRepository appointmentRepository,
        IStaffRepository staffRepository,
        ISalonServiceRepository salonServiceRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IClock clock,
        IStaffLeaveRequestRepository? leaveRequestRepository = null,
        ICustomerRepository? customerRepository = null,
        LoyaltyService? loyaltyService = null,
        IReviewRepository? reviewRepository = null)
    {
        _appointmentRepository = appointmentRepository;
        _staffRepository = staffRepository;
        _salonServiceRepository = salonServiceRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _leaveRequestRepository = leaveRequestRepository;
        _customerRepository = customerRepository;
        _loyaltyService = loyaltyService;
        _reviewRepository = reviewRepository;
    }


    /// <summary>
    /// Backward-compatible constructor for availability queries.
    /// </summary>
    public BookingService(
        IAppointmentRepository appointmentRepository,
        IStaffRepository staffRepository,
        IClock clock)
        : this(
            appointmentRepository,
            staffRepository,
            null!,
            null!,
            null!,
            clock)
    {
    }

    /// <summary>
    /// Creates and persists a new appointment with domain validation and conflict checking.
    /// </summary>
    /// <param name="request">The appointment creation request payload.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A response containing the created appointment read model and unique booking code.</returns>
    /// <exception cref="ValidationException">Thrown when validation fails or slot is conflicting.</exception>
    /// <exception cref="NotFoundException">Thrown when customer, staff, or service does not exist.</exception>
    public async Task<CreateAppointmentResponse> CreateAppointmentAsync(
        CreateAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request == null)
        {
            throw new ValidationException("Request body cannot be null.");
        }

        if (request.CustomerId == Guid.Empty)
        {
            throw new ValidationException("CustomerId is required.");
        }

        if (request.StaffId == Guid.Empty)
        {
            throw new ValidationException("StaffId is required.");
        }

        if (request.ServiceIds != null && request.ServiceIds.Any(id => id == Guid.Empty))
        {
            throw new ValidationException("ServiceIds cannot contain empty identifiers.");
        }

        if (request.ServiceId == Guid.Empty && (request.ServiceIds == null || request.ServiceIds.Count == 0))
        {
            throw new ValidationException("ServiceId is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Date))
        {
            throw new ValidationException("Date cannot be empty. Expected yyyy-MM-dd format.");
        }

        if (!DateOnly.TryParseExact(request.Date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new ValidationException($"Invalid date format '{request.Date}'. Expected yyyy-MM-dd format.");
        }

        var today = DateOnly.FromDateTime(SalonTime.FromUtc(_clock.UtcNow));
        if (date < today)
        {
            throw new ValidationException("Appointment date cannot be in the past.");
        }

        if (string.IsNullOrWhiteSpace(request.Time))
        {
            throw new ValidationException("Time cannot be empty. Expected HH:mm format.");
        }

        if (!TimeOnly.TryParseExact(request.Time.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
        {
            throw new ValidationException($"Invalid time format '{request.Time}'. Expected HH:mm format.");
        }

        if (startTime < OperatingStart || startTime > OperatingEnd)
        {
            throw new ValidationException($"Appointment time must be between {OperatingStart:HH:mm} and {OperatingEnd:HH:mm}.");
        }

        EnsureAppointmentIsNotInPast(date, startTime);
        cancellationToken.ThrowIfCancellationRequested();

        var user = await _userRepository.GetByIdAsync(request.CustomerId, cancellationToken);
        if (user == null || !user.IsActive)
        {
            throw new NotFoundException(nameof(User), request.CustomerId);
        }

        var staff = await _staffRepository.GetByIdAsync(request.StaffId, cancellationToken);
        if (staff == null || !staff.IsActive)
        {
            throw new NotFoundException(nameof(StaffMember), request.StaffId);
        }

        var requestedServiceIds = request.ServiceIds != null && request.ServiceIds.Count > 0
            ? request.ServiceIds.Distinct().ToList()
            : new List<Guid> { request.ServiceId };

        var services = new List<SalonService>();
        foreach (var sid in requestedServiceIds)
        {
            var s = await _salonServiceRepository.GetByIdAsync(sid, cancellationToken);
            if (s == null || !s.IsActive)
            {
                throw new NotFoundException(nameof(SalonService), sid);
            }

            EnsureStaffPerformsService(staff, s);
            services.Add(s);
        }

        var duration = services.Sum(s => s.DurationMinutes > 0 ? s.DurationMinutes : 30);
        var timeSlot = CreateScheduledTimeSlot(staff, date, startTime, duration);
        await EnsureStaffIsNotOnLeaveAsync(staff.Id, timeSlot, cancellationToken);

        var existingStaffAppointments = await _appointmentRepository.GetByStaffAndDateAsync(staff.Id, date, cancellationToken);
        var hasConflict = existingStaffAppointments.Any(a =>
            a.Status != AppointmentStatus.Cancelled &&
            a.Status != AppointmentStatus.NoShow &&
            a.TimeSlot.OverlapsWith(timeSlot));

        if (hasConflict)
        {
            throw new ValidationException("The selected time slot is already booked for this staff member.");
        }

        var bookedServicePrices = services.Select(s => staff.GetServicePrice(s.Id, s.Price)).ToArray();
        var appointmentPrice = bookedServicePrices.Sum();
        var primaryService = services[0];
        var serviceDisplayName = string.Join(" + ", services.Select(s => s.Name));

        var appointment = Appointment.Create(
            user.Id,
            staff.Id,
            primaryService.Id,
            timeSlot,
            appointmentPrice,
            request.Notes,
            requestedServiceIds.Skip(1),
            bookedServicePrices);

        await _appointmentRepository.AddAsync(appointment, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var bookingCode = GenerateBookingCode();
        var appointmentDto = MapToDto(appointment, user.FullName, staff.FullName, serviceDisplayName);

        return new CreateAppointmentResponse(appointmentDto, bookingCode);
    }

    /// <summary>
    /// Returns an appointment by its unique identifier.
    /// </summary>
    /// <param name="id">The appointment GUID identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The appointment read model DTO.</returns>
    /// <exception cref="NotFoundException">Thrown when appointment does not exist.</exception>
    public async Task<AppointmentDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), id);

        var user = await _userRepository.GetByIdAsync(appointment.CustomerId, cancellationToken);
        var staff = await _staffRepository.GetByIdAsync(appointment.StaffId, cancellationToken);
        var serviceNames = await LoadServiceNamesAsync([appointment], cancellationToken);

        return MapToDto(appointment, user?.FullName, staff?.FullName, FormatServiceNames(appointment, serviceNames));
    }

    /// <summary>
    /// Updates the lifecycle status of an appointment.
    /// </summary>
    /// <param name="id">Appointment identifier.</param>
    /// <param name="status">Target status (confirmed, completed, cancelled, no_show).</param>
    /// <param name="reason">Optional cancellation reason.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated appointment read model DTO.</returns>
    /// <exception cref="NotFoundException">Thrown when appointment does not exist.</exception>
    /// <exception cref="ValidationException">Thrown when status is invalid or transition fails.</exception>
    public async Task<AppointmentDto> UpdateStatusAsync(
        Guid id,
        string status,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), id);

        var normalized = status?.Trim().ToLowerInvariant();
        try
        {
            switch (normalized)
            {
                case "confirmed":
                    appointment.Confirm();
                    break;
                case "in_progress":
                case "inprogress":
                    appointment.StartService();
                    break;
                case "completed":
                    appointment.Complete(await CalculateCommissionRateAsync(appointment, cancellationToken));
                    if (_loyaltyService != null)
                        await _loyaltyService.RecordCompletedAppointmentAsync(appointment.CustomerId, appointment.Id, cancellationToken);
                    break;
                case "cancelled":
                    appointment.Cancel(reason);
                    break;
                case "no_show":
                case "noshow":
                    appointment.MarkNoShow();
                    break;
                default:
                    throw new ValidationException($"Invalid appointment status: '{status}'.");
            }
        }
        catch (DomainException ex)
        {
            throw new ValidationException(ex.Message);
        }

        _appointmentRepository.Update(appointment);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var user = await _userRepository.GetByIdAsync(appointment.CustomerId, cancellationToken);
        var staff = await _staffRepository.GetByIdAsync(appointment.StaffId, cancellationToken);
        var serviceNames = await LoadServiceNamesAsync([appointment], cancellationToken);

        return MapToDto(appointment, user?.FullName, staff?.FullName, FormatServiceNames(appointment, serviceNames), user?.PhoneNumber);
    }

    /// <summary>
    /// Records a delay in minutes for an appointment in progress or confirmed.
    /// </summary>
    public async Task<AppointmentDto> RecordDelayAsync(
        Guid id,
        int delayMinutes,
        CancellationToken cancellationToken = default)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), id);

        try
        {
            appointment.RecordDelay(delayMinutes);
        }
        catch (DomainException ex)
        {
            throw new ValidationException(ex.Message);
        }

        _appointmentRepository.Update(appointment);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var user = await _userRepository.GetByIdAsync(appointment.CustomerId, cancellationToken);
        var staff = await _staffRepository.GetByIdAsync(appointment.StaffId, cancellationToken);
        var serviceNames = await LoadServiceNamesAsync([appointment], cancellationToken);

        return MapToDto(appointment, user?.FullName, staff?.FullName, FormatServiceNames(appointment, serviceNames), user?.PhoneNumber);
    }


    /// <summary>
    /// Updates details of an existing appointment (reschedule time, change staff, change service, update price/notes).
    /// </summary>
    public async Task<AppointmentDto> UpdateAppointmentAsync(
        Guid id,
        UpdateAppointmentRequest request,
        CancellationToken cancellationToken = default)
    {
        var appointment = await _appointmentRepository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), id);

        if (!DateOnly.TryParseExact(request.Date.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new ValidationException($"Invalid date format '{request.Date}'. Expected yyyy-MM-dd format.");
        }

        if (!TimeOnly.TryParseExact(request.StartTime.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime))
        {
            throw new ValidationException($"Invalid time format '{request.StartTime}'. Expected HH:mm format.");
        }

        if (startTime < OperatingStart || startTime > OperatingEnd)
        {
            throw new ValidationException($"Appointment time must be between {OperatingStart:HH:mm} and {OperatingEnd:HH:mm}.");
        }

        EnsureAppointmentIsNotInPast(date, startTime);
        var staff = await _staffRepository.GetByIdAsync(request.StaffId, cancellationToken);
        if (staff == null || !staff.IsActive)
        {
            throw new NotFoundException(nameof(StaffMember), request.StaffId);
        }

        if (request.ServiceIds != null && request.ServiceIds.Any(id => id == Guid.Empty))
        {
            throw new ValidationException("ServiceIds cannot contain empty identifiers.");
        }

        List<string> serviceNames;
        bool preserveBundle;
        int duration;
        Guid primaryServiceId;
        IEnumerable<Guid>? updatedAdditionalIds = null;
        IEnumerable<decimal>? updatedBookedPrices = null;
        decimal? computedMultiPrice = null;

        if (request.ServiceIds is { Count: > 0 })
        {
            var distinctServiceIds = request.ServiceIds.Distinct().ToList();
            var bundleServices = new List<SalonService>();
            foreach (var sid in distinctServiceIds)
            {
                var bundleService = await _salonServiceRepository.GetByIdAsync(sid, cancellationToken);
                if (bundleService == null || !bundleService.IsActive)
                {
                    throw new NotFoundException(nameof(SalonService), sid);
                }

                EnsureStaffPerformsService(staff, bundleService);
                bundleServices.Add(bundleService);
            }

            primaryServiceId = bundleServices[0].Id;
            serviceNames = bundleServices.Select(s => s.Name).ToList();
            duration = bundleServices.Sum(s => s.DurationMinutes > 0 ? s.DurationMinutes : 30);
            var prices = bundleServices.Select(s => staff.GetServicePrice(s.Id, s.Price)).ToArray();
            updatedAdditionalIds = distinctServiceIds.Skip(1).ToArray();
            updatedBookedPrices = prices;
            computedMultiPrice = prices.Sum();
            preserveBundle = true;
        }
        else
        {
            if (appointment.ServiceIds.Count > 1 && request.SalonServiceId != appointment.SalonServiceId)
            {
                throw new ValidationException("امکان تغییر خدمت اصلی در نوبت چندسرویسه بدون ارسال لیست خدمات وجود ندارد.");
            }

            var service = await _salonServiceRepository.GetByIdAsync(request.SalonServiceId, cancellationToken);
            if (service == null || !service.IsActive)
            {
                throw new NotFoundException(nameof(SalonService), request.SalonServiceId);
            }

            EnsureStaffPerformsService(staff, service);
            primaryServiceId = service.Id;
            serviceNames = [service.Name];
            preserveBundle = service.Id == appointment.SalonServiceId && appointment.ServiceIds.Count > 1;
            duration = service.DurationMinutes > 0 ? service.DurationMinutes : 30;
            if (preserveBundle)
            {
                foreach (var additionalId in appointment.ServiceIds.Skip(1))
                {
                    var additionalService = await _salonServiceRepository.GetByIdAsync(additionalId, cancellationToken);
                    if (additionalService == null || !additionalService.IsActive)
                    {
                        throw new NotFoundException(nameof(SalonService), additionalId);
                    }

                    EnsureStaffPerformsService(staff, additionalService);
                    serviceNames.Add(additionalService.Name);
                }

                duration = (int)(appointment.TimeSlot.EndTime - appointment.TimeSlot.StartTime).TotalMinutes;
            }
            computedMultiPrice = preserveBundle || service.Price <= 0 ? appointment.Price : service.Price;
        }

        var timeSlot = CreateScheduledTimeSlot(staff, date, startTime, duration);
        await EnsureStaffIsNotOnLeaveAsync(staff.Id, timeSlot, cancellationToken);

        var existingStaffAppointments = await _appointmentRepository.GetByStaffAndDateAsync(staff.Id, date, cancellationToken);
        var hasConflict = existingStaffAppointments.Any(a =>
            a.Id != appointment.Id &&
            a.Status != AppointmentStatus.Cancelled &&
            a.Status != AppointmentStatus.NoShow &&
            a.TimeSlot.OverlapsWith(timeSlot));

        if (hasConflict)
        {
            throw new ValidationException("The selected time slot is already booked for this staff member.");
        }

        var price = request.Price ?? computedMultiPrice ?? appointment.Price;

        try
        {
            appointment.UpdateDetails(
                staff.Id,
                primaryServiceId,
                timeSlot,
                price,
                request.Notes,
                updatedAdditionalIds,
                updatedBookedPrices);
        }
        catch (DomainException ex)
        {
            throw new ValidationException(ex.Message);
        }

        _appointmentRepository.Update(appointment);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var user = await _userRepository.GetByIdAsync(appointment.CustomerId, cancellationToken);

        return MapToDto(appointment, user?.FullName, staff.FullName, string.Join(" + ", serviceNames));
    }

    private async Task<decimal> CalculateCommissionRateAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        var staff = await _staffRepository.GetByIdAsync(appointment.StaffId, cancellationToken);
        if (staff == null)
            return 0m;

        var rates = staff.ServiceCommissionRates;
        decimal GetRate(Guid id) => rates.GetValueOrDefault(id, staff.DefaultCommissionRate);
        var services = appointment.ServiceIds;
        if (services.Count == 1)
            return GetRate(services[0]);

        var bookedPrices = appointment.BookedServicePrices;
        var total = 0m;
        var weightedRates = 0m;
        for (var index = 0; index < services.Count; index++)
        {
            var id = services[index];
            var weight = bookedPrices.Count == services.Count
                ? bookedPrices[index]
                : staff.GetServicePrice(id, (await _salonServiceRepository.GetByIdAsync(id, cancellationToken))?.Price ?? 0m);
            total += weight;
            weightedRates += weight * GetRate(id);
        }

        return total == 0 ? services.Average(GetRate) : weightedRates / total;
    }

    private void EnsureAppointmentIsNotInPast(DateOnly date, TimeOnly startTime)
    {
        if (date.ToDateTime(startTime) < SalonTime.FromUtc(_clock.UtcNow))
            throw new ValidationException("Appointment time cannot be in the past.");
    }

    private static TimeSlot CreateScheduledTimeSlot(StaffMember staff, DateOnly date, TimeOnly startTime, int duration)
    {
        if (duration > (OperatingClosing - startTime).TotalMinutes)
            throw new ValidationException($"Appointment end time exceeds salon operating hours ({OperatingClosing:HH:mm}).");

        var endTime = startTime.AddMinutes(duration);
        if (GetStaffShift(staff, date) is not { } shift || startTime < shift.Start || endTime > shift.End)
            throw new ValidationException("Appointment time falls outside the staff member's working hours.");

        return TimeSlot.Create(date, startTime, endTime);
    }

    private static (TimeOnly Start, TimeOnly End)? GetStaffShift(StaffMember staff, DateOnly date)
    {
        if (string.IsNullOrWhiteSpace(staff.WorkingHoursJson))
            return (OperatingStart, OperatingClosing);

        try
        {
            var days = JsonSerializer.Deserialize<Dictionary<string, StaffShift>>(staff.WorkingHoursJson,
                JsonSerializerOptions.Web);
            var day = days?.FirstOrDefault(entry => string.Equals(entry.Key, date.DayOfWeek.ToString(),
                StringComparison.OrdinalIgnoreCase)).Value;
            if (day is null)
                return (OperatingStart, OperatingClosing);

            if (day.IsActive == false ||
                !TimeOnly.TryParseExact(day.Start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
                !TimeOnly.TryParseExact(day.End, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) ||
                end <= start)
                return null;

            return (start, end);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record StaffShift(string? Start, string? End, bool? IsActive);

    private static void EnsureStaffPerformsService(StaffMember staff, SalonService service)
    {
        if (staff.ServiceIds.Count > 0 && !staff.ServiceIds.Contains(service.Id))
        {
            throw new ValidationException($"Staff member '{staff.FullName}' does not perform the selected service '{service.Name}'.");
        }
    }

    private async Task<Dictionary<Guid, string>> LoadServiceNamesAsync(
        IEnumerable<Appointment> appointments,
        CancellationToken cancellationToken = default)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var id in appointments.SelectMany(a => a.ServiceIds).Distinct())
        {
            var service = await _salonServiceRepository.GetByIdAsync(id, cancellationToken);
            if (service != null)
            {
                names[id] = service.Name;
            }
        }

        return names;
    }

    private static string FormatServiceNames(Appointment appointment, Dictionary<Guid, string> names)
        => string.Join(" + ", appointment.ServiceIds.Select(id => names.GetValueOrDefault(id, "سرویس")));

    private async Task EnsureStaffIsNotOnLeaveAsync(
        Guid staffId,
        TimeSlot timeSlot,
        CancellationToken cancellationToken = default)
    {
        if (_leaveRequestRepository is null)
        {
            return;
        }

        var start = timeSlot.Date.ToDateTime(timeSlot.StartTime, DateTimeKind.Utc);
        var end = timeSlot.Date.ToDateTime(timeSlot.EndTime, DateTimeKind.Utc);
        var approvedLeaves = await _leaveRequestRepository.GetApprovedByStaffAndDateRangeAsync(
            staffId, start, end, cancellationToken);
        if (approvedLeaves.Count > 0)
        {
            throw new ValidationException("The selected time slot overlaps approved leave for this staff member.");
        }
    }

    /// <summary>
    /// Returns all appointments for a given customer identifier, ordered by date descending.
    /// </summary>
    /// <param name="customerId">The customer GUID identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of appointment read model DTOs.</returns>
    /// <exception cref="ValidationException">Thrown when customer ID is empty.</exception>
    /// <exception cref="NotFoundException">Thrown when customer does not exist or is inactive.</exception>
    public async Task<List<AppointmentDto>> GetAppointmentsByCustomerIdAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        if (customerId == Guid.Empty)
        {
            throw new ValidationException("CustomerId cannot be empty.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var profile = _customerRepository == null ? null : await _customerRepository.GetByIdAsync(customerId, cancellationToken);
        if (profile is { IsActive: false })
            throw new NotFoundException("Customer", customerId);

        var user = await _userRepository.GetByIdAsync(profile?.UserId ?? customerId, cancellationToken);
        if (user is { IsActive: false } || (user == null && (profile == null || profile.UserId.HasValue)))
            throw new NotFoundException(nameof(User), customerId);

        if (profile == null && _customerRepository != null && user != null)
            profile = await _customerRepository.GetByUserIdAsync(user.Id, cancellationToken);

        var primaryId = user?.Id ?? customerId;
        var appointments = await _appointmentRepository.GetByCustomerIdAsync(primaryId, cancellationToken);
        if (profile is { IsActive: true } && profile.Id != primaryId)
        {
            appointments.AddRange(await _appointmentRepository.GetByCustomerIdAsync(profile.Id, cancellationToken));
            appointments = appointments.OrderByDescending(appointment => appointment.TimeSlot.Date)
                .ThenByDescending(appointment => appointment.TimeSlot.StartTime).ToList();
        }
        if (appointments.Count == 0)
        {
            return new List<AppointmentDto>();
        }

        var staffIds = appointments.Select(a => a.StaffId).Distinct().ToList();

        var staffDict = new Dictionary<Guid, string>();
        foreach (var sId in staffIds)
        {
            var staff = await _staffRepository.GetByIdAsync(sId, cancellationToken);
            if (staff != null)
            {
                staffDict[sId] = staff.FullName;
            }
        }

        var serviceDict = await LoadServiceNamesAsync(appointments, cancellationToken);

        return appointments.Select(a => MapToDto(
            a,
            profile?.FullName ?? user?.FullName,
            staffDict.GetValueOrDefault(a.StaffId, "پرسنل"),
            FormatServiceNames(a, serviceDict)
        )).ToList();
    }

    /// <summary>
    /// Returns all appointments across the entire salon, ordered by date descending and time descending.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of appointment read model DTOs.</returns>
    public async Task<List<AppointmentDto>> GetAllAppointmentsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var appointments = await _appointmentRepository.GetAllAsync(cancellationToken);
        if (appointments.Count == 0)
        {
            return new List<AppointmentDto>();
        }

        var customerIds = appointments.Select(a => a.CustomerId).Distinct().ToList();
        var staffIds = appointments.Select(a => a.StaffId).Distinct().ToList();

        var customerDict = new Dictionary<Guid, string>();
        foreach (var cId in customerIds)
        {
            var user = await _userRepository.GetByIdAsync(cId, cancellationToken);
            if (user != null)
            {
                customerDict[cId] = user.FullName;
            }
        }

        var staffDict = new Dictionary<Guid, string>();
        foreach (var sId in staffIds)
        {
            var staff = await _staffRepository.GetByIdAsync(sId, cancellationToken);
            if (staff != null)
            {
                staffDict[sId] = staff.FullName;
            }
        }

        var serviceDict = await LoadServiceNamesAsync(appointments, cancellationToken);

        return appointments.Select(a => MapToDto(
            a,
            customerDict.GetValueOrDefault(a.CustomerId, "مشتری"),
            staffDict.GetValueOrDefault(a.StaffId, "پرسنل"),
            FormatServiceNames(a, serviceDict)
        )).ToList();
    }

    /// <summary>
    /// Returns all appointments for a given date in ISO format (yyyy-MM-dd), ordered by start time.
    /// </summary>
    /// <param name="dateString">The target date in yyyy-MM-dd format.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of appointment read model DTOs.</returns>
    /// <exception cref="ValidationException">Thrown when date is empty or invalid format.</exception>
    public async Task<List<AppointmentDto>> GetAppointmentsByDateAsync(
        string dateString,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dateString))
        {
            throw new ValidationException("Date cannot be empty. Expected yyyy-MM-dd format.");
        }

        if (!DateOnly.TryParseExact(dateString.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new ValidationException($"Invalid date format '{dateString}'. Expected yyyy-MM-dd format.");
        }

        return await GetAppointmentsByDateAsync(date, cancellationToken);
    }

    /// <summary>
    /// Returns all appointments for a given <see cref="DateOnly"/> date, ordered by start time.
    /// </summary>
    /// <param name="date">The target date.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of appointment read model DTOs.</returns>
    public async Task<List<AppointmentDto>> GetAppointmentsByDateAsync(
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var appointments = await _appointmentRepository.GetByDateAsync(date, cancellationToken);
        if (appointments.Count == 0)
        {
            return new List<AppointmentDto>();
        }

        var customerIds = appointments.Select(a => a.CustomerId).Distinct().ToList();
        var staffIds = appointments.Select(a => a.StaffId).Distinct().ToList();

        var customerDict = new Dictionary<Guid, string>();
        foreach (var cId in customerIds)
        {
            var user = await _userRepository.GetByIdAsync(cId, cancellationToken);
            if (user != null)
            {
                customerDict[cId] = user.FullName;
            }
        }

        var staffDict = new Dictionary<Guid, string>();
        foreach (var sId in staffIds)
        {
            var staff = await _staffRepository.GetByIdAsync(sId, cancellationToken);
            if (staff != null)
            {
                staffDict[sId] = staff.FullName;
            }
        }

        var serviceDict = await LoadServiceNamesAsync(appointments, cancellationToken);

        return appointments.Select(a => MapToDto(
            a,
            customerDict.GetValueOrDefault(a.CustomerId, "مشتری"),
            staffDict.GetValueOrDefault(a.StaffId, "پرسنل"),
            FormatServiceNames(a, serviceDict)
        )).ToList();
    }

    /// <summary>
    /// Returns all appointments for a given staff member on a specific date, ordered by start time.
    /// </summary>
    public async Task<List<AppointmentDto>> GetAppointmentsByStaffAndDateAsync(
        Guid staffId,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var appointments = await _appointmentRepository.GetByStaffAndDateAsync(staffId, date, cancellationToken);
        if (appointments.Count == 0)
        {
            return new List<AppointmentDto>();
        }

        var customerIds = appointments.Select(a => a.CustomerId).Distinct().ToList();

        var customerDict = new Dictionary<Guid, (string FullName, string PhoneNumber)>();
        foreach (var cId in customerIds)
        {
            var user = await _userRepository.GetByIdAsync(cId, cancellationToken);
            if (user != null)
            {
                customerDict[cId] = (user.FullName, user.PhoneNumber);
            }
        }

        var staff = await _staffRepository.GetByIdAsync(staffId, cancellationToken);
        var staffName = staff?.FullName ?? "پرسنل";

        var serviceDict = await LoadServiceNamesAsync(appointments, cancellationToken);

        return appointments
            .OrderBy(a => a.TimeSlot.StartTime)
            .Select(a =>
            {
                var cust = customerDict.TryGetValue(a.CustomerId, out var c) ? c : (FullName: "مشتری", PhoneNumber: "");
                return MapToDto(
                    a,
                    cust.FullName,
                    staffName,
                    FormatServiceNames(a, serviceDict),
                    cust.PhoneNumber
                );
            }).ToList();
    }

    /// <summary>
    /// Returns all appointments for a given staff member across all dates, ordered by date and start time.
    /// </summary>
    public async Task<List<AppointmentDto>> GetAppointmentsByStaffIdAsync(
        Guid staffId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var allAppointments = await _appointmentRepository.GetAllAsync(cancellationToken);
        var appointments = allAppointments.Where(a => a.StaffId == staffId).ToList();
        if (appointments.Count == 0)
        {
            return new List<AppointmentDto>();
        }

        var customerIds = appointments.Select(a => a.CustomerId).Distinct().ToList();

        var customerDict = new Dictionary<Guid, (string FullName, string PhoneNumber)>();
        foreach (var cId in customerIds)
        {
            var user = await _userRepository.GetByIdAsync(cId, cancellationToken);
            if (user != null)
            {
                customerDict[cId] = (user.FullName, user.PhoneNumber);
            }
        }

        var staff = await _staffRepository.GetByIdAsync(staffId, cancellationToken);
        var staffName = staff?.FullName ?? "پرسنل";

        var serviceDict = await LoadServiceNamesAsync(appointments, cancellationToken);

        return appointments
            .OrderByDescending(a => a.TimeSlot.Date)
            .ThenBy(a => a.TimeSlot.StartTime)
            .Select(a =>
            {
                var cust = customerDict.TryGetValue(a.CustomerId, out var c) ? c : (FullName: "مشتری", PhoneNumber: "");
                return MapToDto(
                    a,
                    cust.FullName,
                    staffName,
                    FormatServiceNames(a, serviceDict),
                    cust.PhoneNumber
                );
            }).ToList();
    }

    /// <summary>
    /// Calculates available time slots for a given date and optional staff member.
    /// </summary>
    /// <param name="dateString">The requested booking date in ISO format (yyyy-MM-dd).</param>
    /// <param name="staffId">Optional staff member identifier. If omitted, checks salon-wide availability across all active staff.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of <see cref="TimeSlotDto"/> representing all daily slots and their availability.</returns>
    /// <exception cref="ValidationException">Thrown when date is empty, invalid format, or in the past.</exception>
    /// <exception cref="NotFoundException">Thrown when the specified staff member does not exist or is inactive.</exception>
    public async Task<List<TimeSlotDto>> GetAvailableTimeSlotsAsync(
        string dateString,
        Guid? staffId = null,
        int? durationMinutes = null,
        CancellationToken cancellationToken = default)
    {
        return await GetAvailableTimeSlotsAsync(dateString, staffId, durationMinutes, null, cancellationToken);
    }

    public async Task<List<TimeSlotDto>> GetAvailableTimeSlotsAsync(
        string dateString,
        Guid? staffId,
        int? durationMinutes,
        IReadOnlyList<Guid>? serviceIds,
        CancellationToken cancellationToken = default)
    {
        var date = ParseRequiredDate(dateString);
        return await GetAvailableTimeSlotsAsync(date, staffId, durationMinutes, serviceIds, cancellationToken);
    }

    /// <summary>
    /// Calculates available time slots for a given <see cref="DateOnly"/> date and optional staff member.
    /// </summary>
    public Task<List<TimeSlotDto>> GetAvailableTimeSlotsAsync(
        DateOnly date,
        Guid? staffId = null,
        int? durationMinutes = null,
        CancellationToken cancellationToken = default)
    {
        return GetAvailableTimeSlotsAsync(date, staffId, durationMinutes, null, cancellationToken);
    }

    public async Task<List<TimeSlotDto>> GetAvailableTimeSlotsAsync(
        DateOnly date,
        Guid? staffId,
        int? durationMinutes,
        IReadOnlyList<Guid>? serviceIds,
        CancellationToken cancellationToken = default)
    {
        var now = SalonTime.FromUtc(_clock.UtcNow);
        var today = DateOnly.FromDateTime(now);
        if (date < today)
        {
            throw new ValidationException("Date cannot be in the past.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var distinctServiceIds = NormalizeServiceIds(serviceIds);
        var services = await LoadActiveServicesAsync(distinctServiceIds, cancellationToken);
        var requiredDuration = durationMinutes.HasValue && durationMinutes.Value > 0
            ? durationMinutes.Value
            : services.Count > 0
                ? services.Sum(s => s.DurationMinutes > 0 ? s.DurationMinutes : SlotIntervalMinutes)
                : SlotIntervalMinutes;

        var dailySlotTimes = GenerateDailySlotTimes();

        List<StaffMember> activeStaff;
        List<Appointment> appointments;
        if (staffId is { } id)
        {
            var staff = await _staffRepository.GetByIdAsync(id, cancellationToken);
            if (staff == null || !staff.IsActive)
                throw new NotFoundException(nameof(StaffMember), id);

            if (distinctServiceIds.Count > 0 && !distinctServiceIds.All(sid => staff.ServiceIds.Contains(sid)))
            {
                return dailySlotTimes.Select(time => new TimeSlotDto(time.ToString("HH:mm"), false)).ToList();
            }

            activeStaff = [staff];
            appointments = await _appointmentRepository.GetByStaffAndDateAsync(id, date, cancellationToken);
        }
        else
        {
            activeStaff = await _staffRepository.GetAllActiveAsync(cancellationToken);
            if (distinctServiceIds.Count > 0)
            {
                activeStaff = activeStaff
                    .Where(s => distinctServiceIds.All(sid => s.ServiceIds.Contains(sid)))
                    .ToList();
            }

            if (activeStaff.Count == 0)
                return dailySlotTimes.Select(time => new TimeSlotDto(time.ToString("HH:mm"), false)).ToList();

            appointments = await _appointmentRepository.GetByDateAsync(date, cancellationToken);
        }

        var schedules = await BuildStaffSchedulesAsync(date, activeStaff, appointments, cancellationToken);

        var result = new List<TimeSlotDto>(dailySlotTimes.Count);
        foreach (var startTime in dailySlotTimes)
        {
            var available = schedules.Values.Any(s => IsSlotAvailableForSchedule(date, now, startTime, requiredDuration, s));
            result.Add(new TimeSlotDto(startTime.ToString("HH:mm"), available));
        }

        return result;
    }

    /// <summary>
    /// Returns per-staff comparison details (salon score, customer satisfaction rating, total price/duration,
    /// and conflict-free time slots) for the given date and selected services.
    /// </summary>
    public async Task<List<StaffComparisonAvailabilityDto>> GetStaffComparisonAvailabilityAsync(
        string dateString,
        IReadOnlyList<Guid>? serviceIds = null,
        int? durationMinutes = null,
        CancellationToken cancellationToken = default)
    {
        var date = ParseRequiredDate(dateString);
        var now = SalonTime.FromUtc(_clock.UtcNow);
        if (date < DateOnly.FromDateTime(now))
        {
            throw new ValidationException("Date cannot be in the past.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var distinctServiceIds = NormalizeServiceIds(serviceIds);
        var services = await LoadActiveServicesAsync(distinctServiceIds, cancellationToken);
        var totalDuration = durationMinutes.HasValue && durationMinutes.Value > 0
            ? durationMinutes.Value
            : services.Count > 0
                ? services.Sum(s => s.DurationMinutes > 0 ? s.DurationMinutes : SlotIntervalMinutes)
                : SlotIntervalMinutes;

        var activeStaff = await _staffRepository.GetAllActiveAsync(cancellationToken);
        var eligibleStaff = distinctServiceIds.Count > 0
            ? activeStaff.Where(s => distinctServiceIds.All(sid => s.ServiceIds.Contains(sid))).ToList()
            : activeStaff;

        if (eligibleStaff.Count == 0)
        {
            return [];
        }

        var appointments = await _appointmentRepository.GetByDateAsync(date, cancellationToken);
        var schedules = await BuildStaffSchedulesAsync(date, eligibleStaff, appointments, cancellationToken);
        var reviewsByStaff = await Common.StaffReviewAggregator.LoadByStaffAsync(_reviewRepository, cancellationToken);
        var dailySlotTimes = GenerateDailySlotTimes();

        var comparison = new List<StaffComparisonAvailabilityDto>(eligibleStaff.Count);
        foreach (var staff in eligibleStaff)
        {
            var totalPrice = services.Sum(s => staff.GetServicePrice(s.Id, s.Price));
            var hasSchedule = schedules.TryGetValue(staff.Id, out var schedule);
            var slots = dailySlotTimes.Select(startTime =>
            {
                var available = hasSchedule && IsSlotAvailableForSchedule(date, now, startTime, totalDuration, schedule);
                return new TimeSlotDto(startTime.ToString("HH:mm"), available);
            }).ToList();

            var availableTimes = slots.Where(s => s.Available).Select(s => s.Time).ToList();
            decimal? customerRatingAverage = null;
            var customerReviewCount = 0;
            if (reviewsByStaff.TryGetValue(staff.Id, out var stats))
            {
                customerRatingAverage = stats.Average;
                customerReviewCount = stats.Count;
            }

            comparison.Add(new StaffComparisonAvailabilityDto(
                staff.Id,
                staff.FullName,
                staff.Slug,
                staff.Role,
                staff.Bio,
                staff.YearsExperience,
                staff.AvatarUrl,
                staff.SalonScore,
                customerRatingAverage,
                customerReviewCount,
                totalPrice,
                totalDuration,
                slots,
                availableTimes,
                true));
        }

        return comparison
            .OrderByDescending(c => c.SalonScore ?? -1m)
            .ThenByDescending(c => c.CustomerRatingAverage ?? -1m)
            .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static DateOnly ParseRequiredDate(string dateString)
    {
        if (string.IsNullOrWhiteSpace(dateString))
        {
            throw new ValidationException("Date cannot be empty. Expected yyyy-MM-dd format.");
        }

        if (!DateOnly.TryParseExact(dateString.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw new ValidationException($"Invalid date format '{dateString}'. Expected yyyy-MM-dd format.");
        }

        return date;
    }

    private static List<Guid> NormalizeServiceIds(IReadOnlyList<Guid>? serviceIds) =>
        serviceIds == null
            ? []
            : serviceIds.Where(id => id != Guid.Empty).Distinct().ToList();

    private async Task<List<SalonService>> LoadActiveServicesAsync(
        IReadOnlyList<Guid> distinctServiceIds,
        CancellationToken cancellationToken)
    {
        var services = new List<SalonService>(distinctServiceIds.Count);
        foreach (var sid in distinctServiceIds)
        {
            var service = await _salonServiceRepository.GetByIdAsync(sid, cancellationToken);
            if (service == null || !service.IsActive)
            {
                throw new NotFoundException(nameof(SalonService), sid);
            }

            services.Add(service);
        }

        return services;
    }

    private async Task<Dictionary<Guid, ((TimeOnly Start, TimeOnly End) Shift, IEnumerable<Appointment> Appointments, List<StaffLeaveRequest> Leaves)>>
        BuildStaffSchedulesAsync(
            DateOnly date,
            List<StaffMember> activeStaff,
            List<Appointment> appointments,
            CancellationToken cancellationToken)
    {
        var appointmentsByStaff = appointments
            .Where(a => a.Status is not (AppointmentStatus.Cancelled or AppointmentStatus.NoShow))
            .ToLookup(a => a.StaffId);
        var startOfDay = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var endOfDay = date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        var schedules = new Dictionary<Guid, ((TimeOnly Start, TimeOnly End), IEnumerable<Appointment>, List<StaffLeaveRequest>)>();
        foreach (var staff in activeStaff)
        {
            if (GetStaffShift(staff, date) is not { } shift)
            {
                continue;
            }

            var leaves = _leaveRequestRepository == null
                ? new List<StaffLeaveRequest>()
                : await _leaveRequestRepository.GetApprovedByStaffAndDateRangeAsync(staff.Id, startOfDay, endOfDay, cancellationToken);
            schedules[staff.Id] = (shift, appointmentsByStaff[staff.Id], leaves);
        }

        return schedules;
    }

    private static bool IsSlotAvailableForSchedule(
        DateOnly date,
        DateTime now,
        TimeOnly startTime,
        int requiredDuration,
        ((TimeOnly Start, TimeOnly End) Shift, IEnumerable<Appointment> Appointments, List<StaffLeaveRequest> Leaves) schedule)
    {
        if (date.ToDateTime(startTime) < now || requiredDuration > (OperatingClosing - startTime).TotalMinutes)
        {
            return false;
        }

        var endTime = startTime.AddMinutes(requiredDuration);
        if (startTime < schedule.Shift.Start || endTime > schedule.Shift.End)
        {
            return false;
        }

        var startsAt = date.ToDateTime(startTime, DateTimeKind.Utc);
        var endsAt = date.ToDateTime(endTime, DateTimeKind.Utc);
        var candidate = TimeSlot.Create(date, startTime, endTime);

        return !schedule.Appointments.Any(a => a.TimeSlot.OverlapsWith(candidate))
            && !schedule.Leaves.Any(l => l.StartDate < endsAt && l.EndDate > startsAt);
    }

    private static AppointmentDto MapToDto(
        Appointment a,
        string? customerName,
        string? staffName,
        string? serviceName,
        string? customerPhone = null)
    {
        return new AppointmentDto(
            a.Id,
            a.CustomerId,
            string.IsNullOrWhiteSpace(customerName) ? "مشتری" : customerName,
            a.StaffId,
            string.IsNullOrWhiteSpace(staffName) ? "پرسنل" : staffName,
            a.SalonServiceId,
            string.IsNullOrWhiteSpace(serviceName) ? "سرویس" : serviceName,
            a.TimeSlot.Date.ToString("yyyy-MM-dd"),
            a.TimeSlot.StartTime.ToString("HH:mm"),
            a.Status.ToString().ToLowerInvariant(),
            a.Price,
            a.Notes,
            a.CreatedAt,
            a.UpdatedAt,
            customerPhone ?? string.Empty,
            a.DelayMinutes,
            a.CommissionRate,
            a.CommissionEarned,
            a.ServiceIds
        );
    }


    private static string GenerateBookingCode()
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var random = Random.Shared;
        var buffer = new char[7];
        buffer[0] = '#';
        for (int i = 1; i < 7; i++)
        {
            buffer[i] = chars[random.Next(chars.Length)];
        }
        return new string(buffer);
    }

    private static List<TimeOnly> GenerateDailySlotTimes()
    {
        var slots = new List<TimeOnly>();
        var current = OperatingStart;

        while (current <= OperatingEnd)
        {
            slots.Add(current);
            current = current.AddMinutes(SlotIntervalMinutes);
        }

        return slots;
    }
}
