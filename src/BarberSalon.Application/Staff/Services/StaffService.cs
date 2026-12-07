using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.Booking.Interfaces;

using BarberSalon.Application.Common;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Reviews.Interfaces;
using BarberSalon.Application.SalonServices.Interfaces;
using BarberSalon.Application.Staff.DTOs;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Domain.Booking.Enums;
using BarberSalon.Domain.Staff.Entities;

namespace BarberSalon.Application.Staff.Services;

/// <summary>
/// Application service orchestrating use cases for staff members.
/// </summary>
public sealed class StaffService
{
    private readonly IStaffRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAppointmentRepository? _appointmentRepository;
    private readonly ISalonServiceRepository? _salonServiceRepository;
    private readonly IUserRepository? _userRepository;
    private readonly IReviewRepository? _reviewRepository;

    /// <summary>Initializes a new instance of <see cref="StaffService"/>.</summary>
    public StaffService(
        IStaffRepository repository,
        IUnitOfWork unitOfWork,
        IAppointmentRepository? appointmentRepository = null,
        ISalonServiceRepository? salonServiceRepository = null,
        IUserRepository? userRepository = null,
        IReviewRepository? reviewRepository = null)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _appointmentRepository = appointmentRepository;
        _salonServiceRepository = salonServiceRepository;
        _userRepository = userRepository;
        _reviewRepository = reviewRepository;
    }

    /// <summary>Returns all active staff members as DTOs.</summary>
    public async Task<List<StaffDto>> GetAllActiveAsync(CancellationToken cancellationToken = default)
    {
        var staff = await _repository.GetAllActiveAsync(cancellationToken);
        var reviews = await StaffReviewAggregator.LoadByStaffAsync(_reviewRepository, cancellationToken);
        return staff.Select(s => MapToDto(s, reviews)).ToList();
    }

    /// <summary>Returns all staff members (active and archived) as DTOs. For Admin use.</summary>
    public async Task<List<StaffDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var staff = await _repository.GetAllAsync(cancellationToken);
        var reviews = await StaffReviewAggregator.LoadByStaffAsync(_reviewRepository, cancellationToken);
        return staff.Select(s => MapToDto(s, reviews)).ToList();
    }

    /// <summary>Returns a single staff member by identifier.</summary>
    /// <exception cref="NotFoundException">Thrown when the staff member is not found.</exception>
    public async Task<StaffDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(StaffMember), id);

        var reviews = await StaffReviewAggregator.LoadByStaffAsync(_reviewRepository, cancellationToken);
        return MapToDto(member, reviews);
    }

    /// <summary>Returns a single staff member by URL slug.</summary>
    /// <exception cref="NotFoundException">Thrown when the staff member is not found.</exception>
    public async Task<StaffDto> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetBySlugAsync(slug, cancellationToken)
            ?? throw new NotFoundException(nameof(StaffMember), slug);

        var reviews = await StaffReviewAggregator.LoadByStaffAsync(_reviewRepository, cancellationToken);
        return MapToDto(member, reviews);
    }

    /// <summary>Returns active staff members who provide the specified salon service.</summary>
    public async Task<List<StaffDto>> GetByServiceIdAsync(Guid serviceId, CancellationToken cancellationToken = default)
    {
        var staff = await _repository.GetByServiceIdAsync(serviceId, cancellationToken);
        var reviews = await StaffReviewAggregator.LoadByStaffAsync(_reviewRepository, cancellationToken);
        return staff.Select(s => MapToDto(s, reviews)).ToList();
    }

    /// <summary>Returns active staff members who provide all specified salon services.</summary>
    public async Task<List<StaffDto>> GetByServiceIdsAsync(
        IReadOnlyList<Guid> serviceIds,
        CancellationToken cancellationToken = default)
    {
        var distinct = serviceIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinct.Count == 0)
        {
            return await GetAllActiveAsync(cancellationToken);
        }

        if (distinct.Count == 1)
        {
            return await GetByServiceIdAsync(distinct[0], cancellationToken);
        }

        var activeStaff = await _repository.GetAllActiveAsync(cancellationToken);
        var reviews = await StaffReviewAggregator.LoadByStaffAsync(_reviewRepository, cancellationToken);
        return activeStaff
            .Where(s => distinct.All(id => s.ServiceIds.Contains(id)))
            .Select(s => MapToDto(s, reviews))
            .ToList();
    }

    /// <summary>Returns a staff member by linked user ID, or null if not found.</summary>
    public async Task<StaffDto?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByUserIdAsync(userId, cancellationToken);
        return member != null ? MapToDto(member) : null;
    }

    /// <summary>Returns a staff member by phone number, or null if not found.</summary>
    public async Task<StaffDto?> GetByPhoneNumberAsync(string phoneNumber, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByPhoneNumberAsync(phoneNumber, cancellationToken);
        return member != null ? MapToDto(member) : null;
    }

    /// <summary>Creates a new staff member.</summary>
    /// <exception cref="ValidationException">Thrown when slug already exists.</exception>
    public async Task<StaffDto> CreateAsync(CreateStaffRequest request, CancellationToken cancellationToken = default)
    {
        var slugExists = await _repository.ExistsBySlugAsync(request.Slug, cancellationToken);
        if (slugExists)
            throw new ValidationException($"A staff member with slug '{request.Slug}' already exists.");

        var normalizedPhone = PhoneNumberNormalizer.Normalize(request.Phone);
        var phoneOwner = await _repository.GetByPhoneNumberAsync(normalizedPhone, cancellationToken);
        if (phoneOwner is not null)
            throw new ValidationException("این شماره موبایل قبلاً برای پرسنل دیگری ثبت شده است.");

        var member = StaffMember.Create(
            request.Name,
            request.Slug,
            normalizedPhone,
            request.Bio,
            request.Role,
            request.YearsExperience,
            request.Specialties,
            request.Services,
            request.UserId,
            request.WorkingHoursJson,
            request.ServicePrices);

        if (request.DefaultCommissionRate > 0 || request.ServiceCommissionRates?.Count > 0)
        {
            member.SetCommissionRates(request.DefaultCommissionRate, request.ServiceCommissionRates);
        }

        if (!string.IsNullOrWhiteSpace(request.AvatarUrl))
        {
            member.UpdateSelfProfile(request.Bio, request.AvatarUrl);
        }

        if (request.SalonId.HasValue)
        {
            member.AssignToSalon(request.SalonId.Value);
        }

        if (request.SalonScore.HasValue)
        {
            member.SetSalonScore(request.SalonScore);
        }

        await SyncLinkedUserAsStaffAsync(member, normalizedPhone, cancellationToken);

        await _repository.AddAsync(member, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapToDto(member);
    }

    /// <summary>Updates an existing staff member.</summary>
    /// <exception cref="NotFoundException">Thrown when not found.</exception>
    /// <exception cref="ValidationException">Thrown when changed slug already exists.</exception>
    public async Task<StaffDto> UpdateAsync(Guid id, UpdateStaffRequest request, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(StaffMember), id);

        if (!string.Equals(member.Slug, request.Slug.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            var slugExists = await _repository.ExistsBySlugAsync(request.Slug, cancellationToken);
            if (slugExists)
                throw new ValidationException($"A staff member with slug '{request.Slug}' already exists.");
        }

        var normalizedPhone = PhoneNumberNormalizer.Normalize(request.Phone);
        var phoneOwner = await _repository.GetByPhoneNumberAsync(normalizedPhone, cancellationToken);
        if (phoneOwner is not null && phoneOwner.Id != id)
            throw new ValidationException("این شماره موبایل قبلاً برای پرسنل دیگری ثبت شده است.");

        member.Update(
            request.Name,
            request.Slug,
            normalizedPhone,
            request.Bio,
            request.Role,
            request.YearsExperience,
            request.Specialties,
            request.Services,
            request.UserId,
            request.WorkingHoursJson ?? member.WorkingHoursJson,
            request.ServicePrices);

        if (request.DefaultCommissionRate.HasValue || request.ServiceCommissionRates != null)
        {
            member.SetCommissionRates(request.DefaultCommissionRate ?? member.DefaultCommissionRate,
                request.ServiceCommissionRates ?? member.ServiceCommissionRates);
        }

        if (request.AvatarUrl != null)
        {
            member.UpdateSelfProfile(request.Bio, request.AvatarUrl);
        }

        if (request.SalonId.HasValue)
        {
            member.AssignToSalon(request.SalonId.Value);
        }

        if (request.SalonScore.HasValue)
        {
            member.SetSalonScore(request.SalonScore);
        }

        await SyncLinkedUserAsStaffAsync(member, normalizedPhone, cancellationToken);

        _repository.Update(member);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapToDto(member);
    }

    private async Task SyncLinkedUserAsStaffAsync(StaffMember member, string normalizedPhone, CancellationToken cancellationToken)
    {
        if (_userRepository is null) return;

        var user = await _userRepository.GetByPhoneNumberAsync(normalizedPhone, cancellationToken);
        if (user is null) return;

        if (member.UserId is null)
            member.LinkUser(user.Id);

        if (user.Role == Domain.Auth.Enums.UserRole.Customer)
        {
            user.UpdateRole(Domain.Auth.Enums.UserRole.Staff);
            _userRepository.Update(user);
        }
    }

    /// <summary>Allows a staff member to self-update their bio and avatar.</summary>
    public async Task<StaffDto> UpdateSelfProfileAsync(Guid staffId, UpdateStaffSelfProfileRequest request, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByIdAsync(staffId, cancellationToken)
            ?? throw new NotFoundException(nameof(StaffMember), staffId);

        member.UpdateSelfProfile(request.Bio, request.AvatarUrl);
        _repository.Update(member);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return MapToDto(member);
    }

    /// <summary>Computes completed appointment counts, revenues, and commissions for a staff member.</summary>
    public async Task<StaffEarningsDto> GetStaffEarningsAsync(
        Guid staffId,
        DateTime? startDate = null,
        DateTime? endDate = null,
        CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByIdAsync(staffId, cancellationToken)
            ?? throw new NotFoundException(nameof(StaffMember), staffId);

        if (_appointmentRepository == null)
        {
            return new StaffEarningsDto(
                member.Id,
                member.FullName,
                0,
                0m,
                0m,
                member.DefaultCommissionRate,
                new List<StaffEarningItemDto>()
            );
        }

        var start = startDate.HasValue ? DateOnly.FromDateTime(startDate.Value) : DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30));
        var end = endDate.HasValue ? DateOnly.FromDateTime(endDate.Value) : DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));

        var appointments = await _appointmentRepository.GetByStaffAndDateRangeAsync(staffId, start, end, cancellationToken);
        var completed = appointments.Where(a => a.Status == AppointmentStatus.Completed).ToList();

        var customerNames = new Dictionary<Guid, string>();
        if (_userRepository != null)
        {
            var customerIds = completed.Select(a => a.CustomerId).Distinct();
            foreach (var cid in customerIds)
            {
                var user = await _userRepository.GetByIdAsync(cid, cancellationToken);
                customerNames[cid] = user?.FullName ?? "مشتری";
            }
        }

        var serviceNames = new Dictionary<Guid, string>();
        if (_salonServiceRepository != null)
        {
            var serviceIds = completed.Select(a => a.SalonServiceId).Distinct();
            foreach (var sid in serviceIds)
            {
                var service = await _salonServiceRepository.GetByIdAsync(sid, cancellationToken);
                serviceNames[sid] = service?.Name ?? "سرویس";
            }
        }

        var items = completed.Select(a => new StaffEarningItemDto(
            a.Id,
            customerNames.TryGetValue(a.CustomerId, out var cName) ? cName : "مشتری",
            serviceNames.TryGetValue(a.SalonServiceId, out var sName) ? sName : "سرویس",
            a.TimeSlot.Date.ToString("yyyy-MM-dd"),
            a.TimeSlot.StartTime.ToString("HH:mm"),
            a.Price,
            a.CommissionRate,
            a.CommissionEarned
        )).ToList();

        var totalRevenue = completed.Sum(a => a.Price);
        var totalCommission = completed.Sum(a => a.CommissionEarned);

        return new StaffEarningsDto(
            member.Id,
            member.FullName,
            completed.Count,
            totalRevenue,
            totalCommission,
            member.DefaultCommissionRate,
            items
        );
    }

    /// <summary>Archives a staff member (soft delete).</summary>
    /// <exception cref="NotFoundException">Thrown when not found.</exception>
    public async Task ArchiveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(StaffMember), id);

        member.Archive();
        _repository.Update(member);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Reactivates an archived staff member.</summary>
    /// <exception cref="NotFoundException">Thrown when not found.</exception>
    public async Task ActivateAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var member = await _repository.GetByIdAsync(id, cancellationToken)
            ?? throw new NotFoundException(nameof(StaffMember), id);

        member.Activate();
        _repository.Update(member);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    internal static StaffDto MapToDto(StaffMember s) => MapToDto(s, null);

    internal static StaffDto MapToDto(
        StaffMember s,
        IReadOnlyDictionary<Guid, (decimal Average, int Count)>? reviewStats)
    {
        decimal? avgRating = null;
        var reviewCount = 0;
        if (reviewStats != null && reviewStats.TryGetValue(s.Id, out var stats))
        {
            avgRating = stats.Average;
            reviewCount = stats.Count;
        }

        return new StaffDto(
            s.Id,
            s.Slug,
            s.FullName,
            s.PhoneNumber,
            s.Bio,
            s.Role,
            s.IsActive,
            s.ServiceIds,
            0,
            s.YearsExperience,
            s.Specialties,
            s.WorkingHoursJson,
            s.CreatedAt,
            s.UpdatedAt,
            s.ServicePrices,
            s.AvatarUrl,
            s.DefaultCommissionRate,
            s.ServiceCommissionRates,
            s.SalonId,
            s.SalonScore,
            avgRating,
            reviewCount
        );
    }
}
