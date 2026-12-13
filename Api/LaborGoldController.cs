// Api/LaborGoldController.cs
using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.LaborGoldIndex.Data;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.LaborGoldIndex.Api;

/// <summary>
/// API controller for Labor-Gold Index queries.
/// </summary>
[ApiController]
[Route("LaborGold")]
[Authorize]
public class LaborGoldController : ControllerBase
{
    /// <summary>
    /// Default number of movies returned by <c>GET /LaborGold/Rankings</c>.
    /// </summary>
    private const int DefaultRankingsLimit = 50;

    /// <summary>
    /// Era labels for <c>GET /LaborGold/Index/{year}</c>, oldest first.
    /// Each label covers the years up to and including <c>LastYear</c>.
    /// </summary>
    private static readonly (int LastYear, string Label)[] Eras =
    {
        (1933, "Classical Gold Standard"),
        (1971, "Bretton Woods (Fixed $35/oz)"),
        (1980, "Post-Nixon Shock Correction"),
        (2000, "Stabilization Era"),
        (2010, "Gold Bull Market"),
    };

    /// <summary>
    /// Era label for years after the last entry in <see cref="Eras"/>.
    /// </summary>
    private const string LatestEra = "Modern Gold Repricing";

    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="LaborGoldController"/> class.
    /// </summary>
    public LaborGoldController(ILibraryManager libraryManager)
    {
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Calculate the LG-adjusted value for arbitrary inputs.
    /// </summary>
    /// <param name="nominalValue">Nominal dollar amount.</param>
    /// <param name="year">The year of the value.</param>
    /// <param name="baseYear">Base year (default 1920, not the configured base year).</param>
    /// <returns>The LG-adjusted value.</returns>
    [HttpGet("Calculate")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public ActionResult<object> Calculate(
        [Required] decimal nominalValue,
        [Required] int year,
        int baseYear = LaborGoldCalculator.DefaultBaseYear)
    {
        var adjusted = LaborGoldCalculator.AdjustToLaborGold(nominalValue, year, baseYear);
        var gt = LaborGoldCalculator.GetGt(year);
        var gBase = LaborGoldCalculator.GetGt(baseYear);
        var ratio = LaborGoldCalculator.GetLaborGoldRatio(year, baseYear);

        if (adjusted is null)
            return BadRequest(new { Error = $"No data available for year {year}" });

        return Ok(new
        {
            NominalValue = nominalValue,
            Year = year,
            BaseYear = baseYear,
            GoldOzBuyableInYear = gt,
            GoldOzBuyableInBaseYear = gBase,
            LaborGoldRatio = ratio,
            AdjustedValue = adjusted,
            Interpretation = string.Create(
                CultureInfo.InvariantCulture,
                $"${nominalValue:N0} in {year} = ${adjusted:N0} in {baseYear} labor-gold dollars")
        });
    }

    /// <summary>
    /// Get the LG index data for a specific year. The ratio is against 1920.
    /// </summary>
    [HttpGet("Index/{year}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<object> GetIndex(int year)
    {
        var gt = LaborGoldCalculator.GetGt(year);
        var income = MedianIncomeData.GetIncome(year);
        var gold = GoldPriceData.GetPrice(year);

        if (gt is null)
            return NotFound(new { Error = $"No data for year {year}" });

        return Ok(new
        {
            Year = year,
            MedianIncome = income,
            GoldPricePerOz = gold,
            OzBuyable = gt,
            LaborGoldRatio1920 = LaborGoldCalculator.GetLaborGoldRatio(year),
            Era = GetEra(year)
        });
    }

    /// <summary>
    /// Get the full historical LG index table: one row per data-point year.
    /// The ratio is against 1920.
    /// </summary>
    [HttpGet("Index")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<object> GetFullIndex()
    {
        var years = GoldPriceData.Prices.Keys
        .Union(MedianIncomeData.Incomes.Keys)
        .Distinct()
        .OrderBy(y => y)
        .Select(year => new
        {
            Year = year,
            MedianIncome = MedianIncomeData.GetIncome(year),
                GoldPrice = GoldPriceData.GetPrice(year),
                OzBuyable = LaborGoldCalculator.GetGt(year),
                Ratio = LaborGoldCalculator.GetLaborGoldRatio(year)
        })
        .Where(x => x.OzBuyable.HasValue);

        return Ok(years);
    }

    /// <summary>
    /// Get movies that have an LG Gross tag, highest LG-adjusted gross first. The gross is
    /// read from the tag, so amounts that display the same (<c>$1.09B</c>) tie; when
    /// UseCriticRatingField is on, Critic Rating holds the precise value and breaks ties.
    /// </summary>
    /// <param name="limit">Maximum number of results (default 50).</param>
    [HttpGet("Rankings")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<object> GetRankings(int limit = DefaultRankingsLimit)
    {
        var config = Plugin.Instance?.Configuration;
        var prefix = config?.TagPrefix ?? LaborGoldTags.DefaultPrefix;
        var criticRatingIsLaborGold = config?.UseCriticRatingField ?? false;
        var grossStart = LaborGoldTags.KeyStart(prefix, LaborGoldTags.GrossKey);
        var tierStart = LaborGoldTags.KeyStart(prefix, LaborGoldTags.TierKey);
        var roiStart = LaborGoldTags.KeyStart(prefix, LaborGoldTags.RoiKey);

        var movies = _libraryManager.GetItemList(new MediaBrowser.Controller.Entities.InternalItemsQuery
        {
            IncludeItemTypes = new[] { Jellyfin.Data.Enums.BaseItemKind.Movie },
            Recursive = true
        })
        .OfType<Movie>()
        .Select(m =>
        {
            var grossTag = m.Tags?.FirstOrDefault(t => t.StartsWith(grossStart, StringComparison.Ordinal));
            var tierTag = m.Tags?.FirstOrDefault(t => t.StartsWith(tierStart, StringComparison.Ordinal));
            var roiTag = m.Tags?.FirstOrDefault(t => t.StartsWith(roiStart, StringComparison.Ordinal));

            return new
            {
                m.Name,
                Year = m.ProductionYear,
                // Fully qualified: inside a controller, MetadataProvider is ControllerBase.MetadataProvider.
                ImdbId = m.GetProviderId(MediaBrowser.Model.Entities.MetadataProvider.Imdb),
                LGAdjustedGross = grossTag is null ? null : LaborGoldTags.ValueOf(grossTag),
                Tier = tierTag is null ? null : LaborGoldTags.ValueOf(tierTag),
                ROI = roiTag is null ? null : LaborGoldTags.ValueOf(roiTag),
                CriticRating = m.CriticRating
            };
        })
        .Where(m => m.LGAdjustedGross is not null)
        .OrderByDescending(m => LaborGoldFormat.TryParseCurrency(m.LGAdjustedGross!, out var gross) ? gross : -1m)
        .ThenByDescending(m => criticRatingIsLaborGold ? m.CriticRating ?? 0 : 0)
        .Take(limit);

        return Ok(movies);
    }

    /// <summary>
    /// Gets the era label for a year.
    /// </summary>
    private static string GetEra(int year)
    {
        foreach (var (lastYear, label) in Eras)
        {
            if (year <= lastYear) return label;
        }

        return LatestEra;
    }
}
