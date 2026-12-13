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
            var tags = item.Tags?.ToList() ?? new List<string>();

            // Remove old LG tags
            tags.RemoveAll(t => t.StartsWith(config.TagPrefix + ":", StringComparison.Ordinal));

            // Add new LG tags
            tags.Add($"{config.TagPrefix}:Gross:{result.FormattedAdjustedGross}");
            tags.Add($"{config.TagPrefix}:ROI:{result.ReturnOnInvestment:F0}%");
            tags.Add($"{config.TagPrefix}:Ratio:{result.LaborGoldRatio:F3}");
            tags.Add($"{config.TagPrefix}:GoldOz:{result.GoldOzBuyable:F1}");

            // Add tier tag for easy filtering
            var tier = result.AdjustedGross switch
            {
                >= 3_000_000_000m => $"{config.TagPrefix}:Tier:Legendary",
                >= 1_000_000_000m => $"{config.TagPrefix}:Tier:Monumental",
                >= 500_000_000m => $"{config.TagPrefix}:Tier:Epic",
                >= 100_000_000m => $"{config.TagPrefix}:Tier:Blockbuster",
                >= 50_000_000m => $"{config.TagPrefix}:Tier:Hit",
                >= 10_000_000m => $"{config.TagPrefix}:Tier:Success",
                _ => $"{config.TagPrefix}:Tier:Modest"
            };
            tags.Add(tier);

            item.Tags = tags.ToArray();
            updated = true;
        }

        // Optionally store in CriticRating for sortability (LG-adjusted gross in millions)
        if (config.UseCriticRatingField)
        {
            item.CriticRating = (float)(result.AdjustedGross / 1_000_000m);
            updated = true;
        }

        // Optionally append to overview
        if (config.AppendToOverview && !string.IsNullOrEmpty(item.Overview))
        {
            var lgSuffix = $"\n\n🪙 Labor-Gold Index ({config.CurrencyLabel}): " +
            $"Gross {result.FormattedAdjustedGross}";

            if (budget > 0)
            {
                lgSuffix += $" | Budget {FormatCurrency(result.AdjustedBudget)}" +
                $" | ROI {result.ReturnOnInvestment:F0}%";
            }

            // Remove old suffix if present
            var overviewLines = item.Overview.Split("\n\n🪙 Labor-Gold Index");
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

        // Try TMDB as fallback or supplement (has worldwide revenue + budget)
        if (!string.IsNullOrEmpty(config?.TmdbApiKey))
        {
            var tmdbId = item.GetProviderId(MetadataProvider.Tmdb);
            if (!string.IsNullOrEmpty(tmdbId))
            {
                try
                {
                    var (tmdbBudget, tmdbGross) = await FetchFromTmdbAsync(
                        tmdbId, config.TmdbApiKey, cancellationToken).ConfigureAwait(false);

                        // Prefer TMDB worldwide gross over OMDB domestic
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
        var url = $"https://www.omdbapi.com/?i={imdbId}&apikey={apiKey}";

        var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        decimal budget = 0;
        decimal gross = 0;

        // OMDB "BoxOffice" is domestic gross (e.g., "$380,000,000")
        if (root.TryGetProperty("BoxOffice", out var boxOffice))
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
        var url = $"https://api.themoviedb.org/3/movie/{tmdbId}?api_key={apiKey}";

        var response = await client.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        decimal budget = 0;
        decimal gross = 0;

        if (root.TryGetProperty("budget", out var budgetProp))
            budget = budgetProp.GetDecimal();

        if (root.TryGetProperty("revenue", out var revenueProp))
            gross = revenueProp.GetDecimal();

        return (budget, gross);
    }

    private static string FormatCurrency(decimal value)
    {
        if (value >= 1_000_000_000m) return $"${value / 1_000_000_000m:F2}B";
        if (value >= 1_000_000m) return $"${value / 1_000_000m:F1}M";
        if (value >= 1_000m) return $"${value / 1_000m:F0}K";
        return $"${value:F0}";
    }
}
