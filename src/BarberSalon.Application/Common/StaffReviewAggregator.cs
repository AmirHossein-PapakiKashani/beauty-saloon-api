using BarberSalon.Application.Reviews.Interfaces;

namespace BarberSalon.Application.Common;

internal static class StaffReviewAggregator
{
    public static async Task<Dictionary<Guid, (decimal Average, int Count)>> LoadByStaffAsync(
        IReviewRepository? reviewRepository,
        CancellationToken cancellationToken)
    {
        if (reviewRepository is null)
        {
            return [];
        }

        var reviews = await reviewRepository.GetAllAsync(cancellationToken: cancellationToken);
        return reviews
            .Where(r => r.StaffId.HasValue && !string.Equals(r.Status, "hidden", StringComparison.OrdinalIgnoreCase))
            .GroupBy(r => r.StaffId!.Value)
            .ToDictionary(
                g => g.Key,
                g => (Math.Round((decimal)g.Average(r => r.Rating), 2), g.Count()));
    }
}
