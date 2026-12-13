// Providers/LaborGoldProcessor.cs
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.LaborGoldIndex.Data;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LaborGoldIndex.Providers;

/// <summary>
/// Fetches box office data, calculates the Labor-Gold adjusted values
/// for a movie and saves them back to the library.
/// </summary>
public class LaborGoldProcessor
{
    /// <summary>
    /// Tiers by minimum LG-adjusted gross (in base-year dollars), highest first.
    /// A movie gets the first tier whose minimum it reaches.
    /// Keep in sync with the tier tables in README.md and Configuration/configPage.html.
    /// </summary>
    private static readonly (decimal MinAdjustedGross, string Name)[] Tiers =
    {
        (3_000_000_000m, "Legendary"),
        (1_000_000_000m, "Monumental"),
        (500_000_000m, "Epic"),
        (100_000_000m, "Blockbuster"),
        (50_000_000m, "Hit"),
        (10_000_000m, "Success"),
    };

    /// <summary>
    /// Tier for movies below every minimum in <see cref="Tiers"/>.
    /// </summary>
    private const string LowestTier = "Modest";

    /// <summary>
    /// Critic Rating holds the LG-adjusted gross in units of this many dollars (millions).
    /// </summary>
    private const decimal CriticRatingUnit = 1_000_000m;

    /// <summary>
    /// Start of the line appended to overviews. An earlier line is found by it and replaced.
    /// </summary>
    private const string OverviewMarker = "\n\n🪙 Labor-Gold Index";

    /// <summary>
    /// Currency label in the overview line, after <see cref="OverviewMarker"/>: {0} = base year.
    /// </summary>
    private const string CurrencyLabelFormat = "{0} Gold-$";

    /// <summary>
    /// OMDb request: {0} = IMDb id, {1} = API key.
    /// </summary>
    private const string OmdbUrlFormat = "https://www.omdbapi.com/?i={0}&apikey={1}";

    /// <summary>
    /// OMDb field holding the domestic gross (e.g., "$380,000,000").
    /// </summary>
    private const string OmdbBoxOfficeField = "BoxOffice";

    /// <summary>
    /// TMDB request: {0} = TMDB id, {1} = API key.
    /// </summary>
    private const string TmdbUrlFormat = "https://api.themoviedb.org/3/movie/{0}?api_key={1}";

    /// <summary>
    /// TMDB field holding the production budget.
    /// </summary>
    private const string TmdbBudgetField = "budget";

    /// <summary>
    /// TMDB field holding the worldwide revenue.
    /// </summary>
    private const string TmdbRevenueField = "revenue";

    private readonly ILogger<LaborGoldProcessor> _logger;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILibraryManager _libraryManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="LaborGoldProcessor"/> class.
    /// </summary>
    public LaborGoldProcessor(
        ILogger<LaborGoldProcessor> logger,
        IHttpClientFactory httpClientFactory,
        ILibraryManager libraryManager)
    {
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _libraryManager = libraryManager;
    }

    /// <summary>
    /// Calculates the LG values for one movie and saves any changes to the library.
    /// </summary>
    /// <param name="item">The movie to process.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c> if the movie was updated.</returns>
    public async Task<bool> ProcessMovieAsync(Movie item, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration;
        if (config is null) return false;

        var year = item.ProductionYear;
        if (!year.HasValue)
        {
            _logger.LogDebug("Skipping {Name}: no production year", item.Name);
            return false;
        }

        // Try to get box office data
        var (budget, gross) = await FetchBoxOfficeDataAsync(item, cancellationToken)
        .ConfigureAwait(false);

        if (gross <= 0)
        {
            _logger.LogDebug("Skipping {Name}: no box office data found", item.Name);
            return false;
        }

        // Calculate LG-adjusted values
        var result = LaborGoldCalculator.Calculate(
            budget,
            gross,
            year.Value,
            config.BaseYear);

        if (result is null)
        {
            _logger.LogWarning(
                "Could not calculate LG index for {Name} ({Year}): missing historical data",
                               item.Name, year.Value);
            return false;
        }

        _logger.LogInformation(
            "LG Index for {Name} ({Year}): Nominal ${Gross:N0} → LG-Adjusted {Adjusted} " +
            "(Ratio: {Ratio:F3}, Oz buyable: {Oz:F1})",
                               item.Name,
                               year.Value,
                               gross,
                               result.FormattedAdjustedGross,
                               result.LaborGoldRatio,
                               result.GoldOzBuyable);

        var updated = false;

        // Store LG data as tags
        if (config.AddLaborGoldTags)
        {
            var prefix = LaborGoldTags.PrefixOrDefault(config.TagPrefix);
            var ownTagStart = LaborGoldTags.AnyKeyStart(prefix);
            var tags = item.Tags?.ToList() ?? new List<string>();

            // Remove old LG tags
            tags.RemoveAll(t => t.StartsWith(ownTagStart, StringComparison.Ordinal));

            // Add new LG tags (ROI only when a budget is known; otherwise it would read 0%)
            tags.Add(LaborGoldTags.Build(prefix, LaborGoldTags.GrossKey, result.FormattedAdjustedGross));
            if (budget > 0)
            {
                tags.Add(LaborGoldTags.Build(prefix, LaborGoldTags.RoiKey, LaborGoldFormat.Percent(result.ReturnOnInvestment)));
            }

            tags.Add(LaborGoldTags.Build(prefix, LaborGoldTags.RatioKey, LaborGoldFormat.Ratio(result.LaborGoldRatio)));
            tags.Add(LaborGoldTags.Build(prefix, LaborGoldTags.GoldOzKey, LaborGoldFormat.GoldOz(result.GoldOzBuyable)));

            // Add tier tag for easy filtering
            tags.Add(LaborGoldTags.Build(prefix, LaborGoldTags.TierKey, GetTier(result.AdjustedGross)));

            item.Tags = tags.ToArray();
            updated = true;
        }

        // Optionally store in CriticRating for sortability (LG-adjusted gross in millions)
        if (config.UseCriticRatingField)
        {
            item.CriticRating = (float)(result.AdjustedGross / CriticRatingUnit);
            updated = true;
        }

        // Optionally append to overview
        if (config.AppendToOverview && !string.IsNullOrEmpty(item.Overview))
        {
            var currencyLabel = string.Format(CultureInfo.InvariantCulture, CurrencyLabelFormat, config.BaseYear);
            var lgSuffix = $"{OverviewMarker} ({currencyLabel}): Gross {result.FormattedAdjustedGross}";

            if (budget > 0)
            {
                lgSuffix += $" | Budget {LaborGoldFormat.Currency(result.AdjustedBudget)}" +
                $" | ROI {LaborGoldFormat.Percent(result.ReturnOnInvestment)}";
            }

            // Remove old suffix if present
            var overviewLines = item.Overview.Split(OverviewMarker);
            item.Overview = overviewLines[0] + lgSuffix;
            updated = true;
        }

        if (updated)
        {
            await _libraryManager.UpdateItemAsync(
                item,
                item.GetParent(),
                ItemUpdateType.MetadataEdit,
                cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }

    /// <summary>
    /// Gets the tier name for an LG-adjusted gross.
    /// </summary>
    private static string GetTier(decimal adjustedGross)
    {
        foreach (var (minAdjustedGross, name) in Tiers)
        {
            if (adjustedGross >= minAdjustedGross) return name;
        }

        return LowestTier;
    }

    /// <summary>
    /// Fetches box office data from OMDB and/or TMDB.
    /// </summary>
    private async Task<(decimal Budget, decimal Gross)> FetchBoxOfficeDataAsync(
        Movie item,
        CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration;
        decimal budget = 0;
        decimal gross = 0;

        // Try OMDB first (has BoxOffice field for domestic gross)
        if (!string.IsNullOrEmpty(config?.OmdbApiKey))
        {
            var imdbId = item.GetProviderId(MetadataProvider.Imdb);
            if (!string.IsNullOrEmpty(imdbId))
            {
                try
                {
                    var (omdbBudget, omdbGross) = await FetchFromOmdbAsync(
                        imdbId, config.OmdbApiKey, cancellationToken).ConfigureAwait(false);
                        if (omdbGross > 0) gross = omdbGross;
                        if (omdbBudget > 0) budget = omdbBudget;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "OMDB fetch failed for {ImdbId}", imdbId);
                }
            }
        }

        // Then TMDB (worldwide revenue + budget)
        if (!string.IsNullOrEmpty(config?.TmdbApiKey))
        {
            var tmdbId = item.GetProviderId(MetadataProvider.Tmdb);
            if (!string.IsNullOrEmpty(tmdbId))
            {
                try
                {
                    var (tmdbBudget, tmdbGross) = await FetchFromTmdbAsync(
                        tmdbId, config.TmdbApiKey, cancellationToken).ConfigureAwait(false);

                        // Keep the larger figures; TMDB's worldwide gross is usually above OMDB's domestic
                        if (tmdbGross > gross) gross = tmdbGross;
                        if (tmdbBudget > budget) budget = tmdbBudget;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "TMDB fetch failed for {TmdbId}", tmdbId);
                }
            }
        }

        return (budget, gross);
    }

    private async Task<(decimal Budget, decimal Gross)> FetchFromOmdbAsync(
        string imdbId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient();
        var url = string.Format(CultureInfo.InvariantCulture, OmdbUrlFormat, imdbId, apiKey);

        var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        decimal budget = 0;
        decimal gross = 0;

        // OMDB "BoxOffice" is domestic gross (e.g., "$380,000,000"); OMDB has no budget field
        if (root.TryGetProperty(OmdbBoxOfficeField, out var boxOffice))
        {
            var cleaned = boxOffice.GetString()?.Replace("$", "").Replace(",", "");
            if (decimal.TryParse(cleaned, CultureInfo.InvariantCulture, out var val))
                gross = val;
        }

        return (budget, gross);
    }

    private async Task<(decimal Budget, decimal Gross)> FetchFromTmdbAsync(
        string tmdbId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var client = _httpClientFactory.CreateClient();
        var url = string.Format(CultureInfo.InvariantCulture, TmdbUrlFormat, tmdbId, apiKey);

        var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        decimal budget = 0;
        decimal gross = 0;

        if (root.TryGetProperty(TmdbBudgetField, out var budgetProp))
            budget = budgetProp.GetDecimal();

        if (root.TryGetProperty(TmdbRevenueField, out var revenueProp))
            gross = revenueProp.GetDecimal();

        return (budget, gross);
    }
}
