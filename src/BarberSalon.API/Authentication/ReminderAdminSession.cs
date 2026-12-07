using Microsoft.AspNetCore.DataProtection;
using System.Security.Cryptography;

namespace BarberSalon.API.Authentication;

/// <summary>Protects the admin session proof required for reminder writes.</summary>
public sealed class ReminderAdminSession(IDataProtectionProvider provider)
{
    public const string Claim = "verified_reminder_admin";
    public const string Policy = "ReminderAdmin";

    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(30);

    private readonly ITimeLimitedDataProtector _protector =
        provider.CreateProtector("BarberSalon.ReminderAdmin.v1").ToTimeLimitedDataProtector();

    /// <summary>Attaches proof that the admin authenticated through the login endpoint.</summary>
    public string Protect(string session) => $"{session}_{_protector.Protect(session, DefaultLifetime)}";

    /// <summary>Checks that the proof belongs to this session and is still valid.</summary>
    public bool IsValid(string session, string proof)
    {
        try
        {
            return _protector.Unprotect(proof) == session;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
