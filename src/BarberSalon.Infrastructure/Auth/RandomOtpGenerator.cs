using System.Globalization;
using System.Security.Cryptography;
using BarberSalon.Application.Auth.Interfaces;

namespace BarberSalon.Infrastructure.Auth;

/// <inheritdoc cref="IOtpGenerator"/>
public sealed class RandomOtpGenerator : IOtpGenerator
{
    /// <inheritdoc/>
    public string Generate()
    {
        string code;
        do
        {
            code = RandomNumberGenerator.GetInt32(10_000, 100_000).ToString(CultureInfo.InvariantCulture);
        }
        while (code == IOtpGenerator.RetiredFixedCode);

        return code;
    }
}
