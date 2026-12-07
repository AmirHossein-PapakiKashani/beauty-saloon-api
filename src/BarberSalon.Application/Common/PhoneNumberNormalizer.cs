namespace BarberSalon.Application.Common;

/// <summary>
/// Normalizes Iranian mobile phone numbers into the canonical 09xxxxxxxxx format.
/// </summary>
public static class PhoneNumberNormalizer
{
    /// <summary>
    /// Normalizes common Iranian phone inputs (+989..., 989..., 9..., spaced/dashed) to 09xxxxxxxxx.
    /// </summary>
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var cleaned = input.Trim().Replace(" ", "").Replace("-", "");
        if (cleaned.StartsWith("+98", StringComparison.Ordinal))
        {
            cleaned = "0" + cleaned[3..];
        }
        else if (cleaned.StartsWith("98", StringComparison.Ordinal) && cleaned.Length == 12)
        {
            cleaned = "0" + cleaned[2..];
        }
        else if (cleaned.StartsWith('9') && cleaned.Length == 10)
        {
            cleaned = "0" + cleaned;
        }

        return cleaned;
    }
}
