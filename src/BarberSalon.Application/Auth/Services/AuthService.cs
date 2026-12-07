using System.Text.RegularExpressions;
using BarberSalon.Application.Auth.DTOs;
using BarberSalon.Application.Auth.Interfaces;
using BarberSalon.Application.Common;
using BarberSalon.Application.Common.Exceptions;
using BarberSalon.Application.Common.Interfaces;
using BarberSalon.Application.Staff.Interfaces;
using BarberSalon.Domain.Auth.Entities;
using BarberSalon.Domain.Auth.Enums;
using Microsoft.Extensions.Logging;

namespace BarberSalon.Application.Auth.Services;

/// <summary>
/// Application service orchestrating authentication and OTP lifecycle operations.
/// </summary>
public sealed class AuthService
{
    private static readonly Regex PhoneRegex = new(@"^(?:0|\+98)?9\d{9}$", RegexOptions.Compiled);
    private static readonly Regex NumericCodeRegex = new(@"^\d{5}$", RegexOptions.Compiled);
    private const int DefaultTtlSeconds = 300;
    public const int DefaultResendCooldownSeconds = 90;
    public const int DefaultTokenLifetimeDays = 30;

    private readonly IOtpCodeRepository _otpRepository;
    private readonly IUserRepository _userRepository;
    private readonly ISmsService _smsService;
    private readonly IOtpGenerator _otpGenerator;
    private readonly IClock _clock;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IStaffRepository? _staffRepository;
    private readonly ILogger<AuthService>? _logger;
    private readonly int _resendCooldownSeconds;

    /// <summary>
    /// Initializes a new instance of <see cref="AuthService"/>.
    /// </summary>
    public AuthService(
        IOtpCodeRepository otpRepository,
        IUserRepository userRepository,
        ISmsService smsService,
        IOtpGenerator otpGenerator,
        IClock clock,
        IUnitOfWork unitOfWork,
        IStaffRepository? staffRepository = null,
        ILogger<AuthService>? logger = null,
        int resendCooldownSeconds = DefaultResendCooldownSeconds)
    {
        _otpRepository = otpRepository;
        _userRepository = userRepository;
        _smsService = smsService;
        _otpGenerator = otpGenerator;
        _clock = clock;
        _unitOfWork = unitOfWork;
        _staffRepository = staffRepository;
        _logger = logger;
        _resendCooldownSeconds = Math.Max(0, resendCooldownSeconds);
    }


    /// <summary>
    /// Issues and sends a 5-digit OTP code to the requested phone number.
    /// Invalidates any previously active OTP codes for this number.
    /// </summary>
    /// <param name="request">The OTP send request containing the recipient phone number.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A response indicating successful delivery and expiration seconds.</returns>
    /// <exception cref="ValidationException">Thrown when phone number is missing or has an invalid format.</exception>
    public async Task<SendOtpResponse> SendOtpAsync(
        SendOtpRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            throw new ValidationException("Phone number is required.");
        }

        var normalizedPhone = PhoneNumberNormalizer.Normalize(request.PhoneNumber);
        if (!PhoneRegex.IsMatch(normalizedPhone))
        {
            throw new ValidationException("Invalid phone number format. Must be a valid 11-digit mobile number.");
        }

        if (IsRegisterMode(request.Mode))
        {
            var existingUser = await _userRepository.GetByPhoneNumberAsync(normalizedPhone, cancellationToken);
            if (existingUser is not null)
            {
                throw new ValidationException("این شماره موبایل از قبل ثبت شده است.");
            }

            if (!string.IsNullOrWhiteSpace(request.Role))
            {
                _ = ParseRegistrationRole(request.Role);
            }
        }

        var now = _clock.UtcNow;

        var activeOtps = await _otpRepository.GetActiveListByPhoneNumberAsync(normalizedPhone, now, cancellationToken);
        var latestActive = activeOtps.OrderByDescending(o => o.CreatedAt).FirstOrDefault();
        if (latestActive is not null && _resendCooldownSeconds > 0)
        {
            var cooldown = TimeSpan.FromSeconds(_resendCooldownSeconds);
            var elapsed = now - latestActive.CreatedAt;
            if (elapsed < cooldown)
            {
                var remainingSeconds = Math.Max(1, (int)Math.Ceiling((cooldown - elapsed).TotalSeconds));
                throw new RateLimitException(
                    $"لطفاً {remainingSeconds} ثانیه دیگر برای ارسال مجدد کد صبر کنید.",
                    remainingSeconds);
            }
        }

        // Invalidate any previously active OTPs for this phone number
        foreach (var activeOtp in activeOtps)
        {
            activeOtp.Invalidate();
        }

        var code = _otpGenerator.Generate();

        _logger?.LogInformation("OTP issued for {PhoneNumber}.", normalizedPhone);

        // Create domain entity with 5-minute TTL
        var otpCode = OtpCode.Create(normalizedPhone, code, now, TimeSpan.FromSeconds(DefaultTtlSeconds));

        await _otpRepository.AddAsync(otpCode, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        await _smsService.SendOtpAsync(normalizedPhone, code, cancellationToken);

        return new SendOtpResponse(true, DefaultTtlSeconds, _resendCooldownSeconds);
    }

    /// <summary>
    /// Verifies the provided 5-digit OTP code against the active record for the phone number.
    /// If valid, consumes the code and returns the authenticated user (creating a new customer account if first-time login).
    /// </summary>
    /// <param name="request">The verification request containing phone number and OTP code.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A response with authentication status, user profile details, and new user flag.</returns>
    /// <exception cref="ValidationException">Thrown when inputs are invalid or OTP code is invalid/expired.</exception>
    public async Task<VerifyOtpResponse> VerifyOtpAsync(
        VerifyOtpRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            throw new ValidationException("Phone number is required.");
        }

        if (string.IsNullOrWhiteSpace(request.Code))
        {
            throw new ValidationException("OTP code is required.");
        }

        var normalizedPhone = PhoneNumberNormalizer.Normalize(request.PhoneNumber);
        if (!PhoneRegex.IsMatch(normalizedPhone))
        {
            throw new ValidationException("Invalid phone number format. Must be a valid 11-digit mobile number.");
        }

        if (IsRegisterMode(request.Mode))
        {
            var existingForRegister = await _userRepository.GetByPhoneNumberAsync(normalizedPhone, cancellationToken);
            if (existingForRegister is not null)
            {
                throw new ValidationException("این شماره موبایل از قبل ثبت شده است.");
            }
        }

        var code = request.Code.Trim();
        if (!NumericCodeRegex.IsMatch(code))
        {
            throw new ValidationException("OTP code must be exactly 5 digits.");
        }

        var now = _clock.UtcNow;

        if (code == IOtpGenerator.RetiredFixedCode)
        {
            throw new ValidationException("Invalid or expired OTP code.");
        }

        var activeOtp = await _otpRepository.GetActiveByPhoneNumberAsync(normalizedPhone, now, cancellationToken);
        if (activeOtp is null || activeOtp.Code != code)
        {
            throw new ValidationException("Invalid or expired OTP code.");
        }

        // Retrieve existing user or create a new user profile
        var user = await _userRepository.GetByPhoneNumberAsync(normalizedPhone, cancellationToken);
        var isNewUser = false;

        var matchingStaff = _staffRepository != null
            ? await _staffRepository.GetByPhoneNumberAsync(normalizedPhone, cancellationToken)
            : null;

        if (user is null)
        {
            var initialRole = ResolveRegistrationRole(request.Role, matchingStaff);
            activeOtp.MarkAsUsed(now);

            isNewUser = true;
            var initialName = matchingStaff?.FullName;

            user = User.Create(normalizedPhone, now, initialRole, initialName);
            user.TouchActive(now);
            await _userRepository.AddAsync(user, cancellationToken);

            if (matchingStaff != null)
            {
                matchingStaff.LinkUser(user.Id);
                _staffRepository?.Update(matchingStaff);
            }
        }
        else
        {
            activeOtp.MarkAsUsed(now);

            if (matchingStaff is { IsActive: true })
            {
                if (matchingStaff.UserId != user.Id)
                {
                    matchingStaff.LinkUser(user.Id);
                    _staffRepository?.Update(matchingStaff);
                }

                if (user.Role == UserRole.Customer)
                {
                    user.UpdateRole(UserRole.Staff);
                }
            }

            user.TouchActive(now);
            _userRepository.Update(user);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);


        var userDto = new UserDto(
            user.Id,
            user.PhoneNumber,
            user.FullName,
            user.Role.ToString(),
            user.CreatedAt);

        var token = CreateToken(user, user.Role, now, out var expiresAt);
        return new VerifyOtpResponse(true, userDto, isNewUser, token, expiresAt);
    }

    internal static string CreateToken(User user, UserRole activeRole, DateTime nowUtc, out DateTime expiresAt)
    {
        expiresAt = nowUtc.AddDays(DefaultTokenLifetimeDays);
        var expUnix = new DateTimeOffset(expiresAt).ToUnixTimeSeconds();
        var payload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{user.PhoneNumber}:{activeRole}:{expUnix}"));
        return $"bs_{user.Id:N}_{payload}";
    }


    private static bool IsRegisterMode(string? mode) =>
        string.Equals(mode?.Trim(), "register", StringComparison.OrdinalIgnoreCase);

    private static UserRole ResolveRegistrationRole(string? requestedRole, Domain.Staff.Entities.StaffMember? matchingStaff)
    {
        if (string.IsNullOrWhiteSpace(requestedRole))
            return matchingStaff is { IsActive: true } ? UserRole.Staff : UserRole.Customer;

        return ParseRegistrationRole(requestedRole);
    }

    private static UserRole ParseRegistrationRole(string requestedRole) =>
        requestedRole.Trim().ToLowerInvariant() switch
        {
            "customer" => UserRole.Customer,
            "staff" => UserRole.Staff,
            "admin" => UserRole.Admin,
            "superadmin" => throw new ValidationException("ثبت‌نام مستقیم با نقش سوپرادمین مجاز نیست."),
            _ => throw new ValidationException("نقش انتخاب‌شده معتبر نیست.")
        };

    private static UserRole ParseTargetRole(string targetRole) =>
        targetRole.Trim().ToLowerInvariant() switch
        {
            "customer" => UserRole.Customer,
            "staff" => UserRole.Staff,
            "admin" => UserRole.Admin,
            "superadmin" => UserRole.SuperAdmin,
            _ => throw new ValidationException("نقش انتخاب‌شده معتبر نیست.")
        };

    private static bool CanSwitchToRole(UserRole baseRole, UserRole targetRole) =>
        targetRole == UserRole.Customer ||
        targetRole == baseRole ||
        (baseRole == UserRole.SuperAdmin && targetRole == UserRole.Admin);

    /// <summary>
    /// Issues a session token under an allowed active role (e.g., Staff/Admin acting as Customer or returning to their base role).
    /// </summary>
    public async Task<SwitchRoleResponse> SwitchRoleAsync(
        Guid userId,
        SwitchRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.TargetRole))
        {
            throw new ValidationException("نقش انتخاب‌شده معتبر نیست.");
        }

        var targetRole = ParseTargetRole(request.TargetRole);
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            throw new NotFoundException(nameof(User), userId);
        }

        if (!user.IsActive)
        {
            throw new ForbiddenException("حساب کاربری غیرفعال است.");
        }

        if (!CanSwitchToRole(user.Role, targetRole))
        {
            throw new ForbiddenException("شما مجوز تغییر به این نقش را ندارید.");
        }

        var now = _clock.UtcNow;
        var token = CreateToken(user, targetRole, now, out var expiresAt);
        var userDto = new UserDto(
            user.Id,
            user.PhoneNumber,
            user.FullName,
            user.Role.ToString(),
            user.CreatedAt);

        return new SwitchRoleResponse(
            true,
            userDto,
            user.Role.ToString(),
            targetRole.ToString(),
            token,
            expiresAt);
    }

    /// <summary>
    /// Returns the authenticated user's base role, current active role, and switchable roles.
    /// </summary>
    public async Task<AuthSessionInfoDto> GetCurrentSessionAsync(
        Guid userId,
        string? activeRoleClaim,
        CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            throw new NotFoundException(nameof(User), userId);
        }

        var activeRole = Enum.TryParse<UserRole>(activeRoleClaim, true, out var parsed) && CanSwitchToRole(user.Role, parsed)
            ? parsed
            : user.Role;

        var availableRoles = new List<string> { user.Role.ToString() };
        if (user.Role != UserRole.Customer)
        {
            availableRoles.Add(nameof(UserRole.Customer));
        }

        var userDto = new UserDto(
            user.Id,
            user.PhoneNumber,
            user.FullName,
            user.Role.ToString(),
            user.CreatedAt);

        return new AuthSessionInfoDto(
            userDto,
            user.Role.ToString(),
            activeRole.ToString(),
            user.Role != UserRole.Customer,
            availableRoles);
    }
}
