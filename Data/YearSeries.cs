// Data/YearSeries.cs
using System.Collections.Generic;

namespace Jellyfin.Plugin.LaborGoldIndex.Data;

/// <summary>
/// Year lookup shared by the historical datasets (<see cref="GoldPriceData"/> and
/// <see cref="MedianIncomeData"/>).
/// </summary>
public static class YearSeries
{
    /// <summary>
    /// Earliest year the datasets answer for (their first data point).
    /// </summary>
    public const int MinYear = 1900;

    /// <summary>
    /// Latest year the datasets answer for. Years after the last data point,
    /// up to this one, reuse the last data point's value.
    /// </summary>
    public const int MaxYear = 2030;

    /// <summary>
    /// Gets the value for a year: the data point itself if there is one, otherwise a linear
    /// interpolation between the nearest data points on either side, or the last data point's
    /// value for years after it.
    /// </summary>
    /// <param name="series">Data points by year.</param>
    /// <param name="year">The year to look up.</param>
    /// <returns>The value, or null outside <see cref="MinYear"/>–<see cref="MaxYear"/>.</returns>
    public static decimal? Lookup(SortedDictionary<int, decimal> series, int year)
    {
        if (series.TryGetValue(year, out var exact)) return exact;
        if (year < MinYear || year > MaxYear) return null;

        int? lowerYear = null, upperYear = null;
        decimal lowerValue = 0, upperValue = 0;

        foreach (var (pointYear, value) in series)
        {
            if (pointYear <= year) { lowerYear = pointYear; lowerValue = value; }
            if (pointYear >= year && upperYear is null) { upperYear = pointYear; upperValue = value; }
        }

        if (lowerYear is null) return null; // before the first data point
        if (upperYear is null) return lowerValue; // after the last data point

        // Linear interpolation
        var fraction = (decimal)(year - lowerYear.Value) / (upperYear.Value - lowerYear.Value);
        return lowerValue + (upperValue - lowerValue) * fraction;
    }
}
