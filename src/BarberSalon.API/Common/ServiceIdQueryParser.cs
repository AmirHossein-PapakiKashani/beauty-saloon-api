using BarberSalon.Application.Common.Exceptions;

namespace BarberSalon.API.Common;

internal static class ServiceIdQueryParser
{
    public static List<Guid> Parse(Guid? serviceId, string[]? serviceIds)
    {
        var result = new List<Guid>();
        if (serviceId.HasValue && serviceId.Value != Guid.Empty)
        {
            result.Add(serviceId.Value);
        }

        if (serviceIds is null || serviceIds.Length == 0)
        {
            return result;
        }

        foreach (var raw in serviceIds)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            foreach (var part in raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!Guid.TryParse(part, out var parsed) || parsed == Guid.Empty)
                {
                    throw new ValidationException($"Invalid service identifier '{part}' in serviceIds.");
                }

                if (!result.Contains(parsed))
                {
                    result.Add(parsed);
                }
            }
        }

        return result;
    }
}
