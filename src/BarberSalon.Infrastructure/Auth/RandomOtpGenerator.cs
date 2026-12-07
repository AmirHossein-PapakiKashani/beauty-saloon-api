using System.Globalization;
using System.Security.Cryptography;
using BarberSalon.Application.Auth.Interfaces;
using Microsoft.Extensions.Configuration;

namespace BarberSalon.Infrastructure.Auth;

/// <inheritdoc cref="IOtpGenerator"/>
public sealed class RandomOtpGenerator : IOtpGenerator
{
    private readonly IConfiguration? _configuration;

    public RandomOtpGenerator(IConfiguration? configuration = null)
    {
        _configuration = configuration;
    }

    /// <inheritdoc/>
    public string Generate()
    {
        var fixedCode = _configuration?["Otp:FixedTestCode"]?.Trim();
        if (!string.IsNullOrEmpty(fixedCode) &&
            fixedCode.Length == 5 &&
            fixedCode.All(char.IsAsciiDigit) &&
            fixedCode != IOtpGenerator.RetiredFixedCode)
        {
            return fixedCode;
        }

        string code;
        do
        {
            code = RandomNumberGenerator.GetInt32(10_000, 100_000).ToString(CultureInfo.InvariantCulture);
        }
        while (code == IOtpGenerator.RetiredFixedCode);

        return code;
    }
}
