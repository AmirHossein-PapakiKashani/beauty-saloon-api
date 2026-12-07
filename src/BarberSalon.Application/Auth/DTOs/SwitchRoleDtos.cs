namespace BarberSalon.Application.Auth.DTOs;

/// <summary>
/// Request payload to switch the active role in the current user session.
/// </summary>
public sealed record SwitchRoleRequest(string TargetRole);

/// <summary>
/// Response payload returned after switching the active session role.
/// </summary>
public sealed record SwitchRoleResponse(
    bool Success,
    UserDto User,
    string BaseRole,
    string ActiveRole,
    string Token,
    DateTime ExpiresAt);

/// <summary>
/// Session metadata describing base role, current active role, and allowed role transitions.
/// </summary>
public sealed record AuthSessionInfoDto(
    UserDto User,
    string BaseRole,
    string ActiveRole,
    bool CanSwitchToCustomer,
    IReadOnlyList<string> AvailableRoles);
