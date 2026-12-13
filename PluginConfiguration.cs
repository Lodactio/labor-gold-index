// PluginConfiguration.cs
using Jellyfin.Plugin.LaborGoldIndex.Data;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.LaborGoldIndex.Configuration;

/// <summary>
/// Configuration for the Labor-Gold Index plugin.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the OMDB API key for fetching box office data (U.S. domestic gross; OMDB has no budgets).
    /// Free tier: 1,000 requests/day at https://www.omdbapi.com/apikey.aspx
    /// </summary>
    public string OmdbApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the TMDB API key, for worldwide revenue and production budgets.
    /// When both keys are set, the larger gross of the two is used.
    /// </summary>
    public string TmdbApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the base year whose labor-gold dollars adjusted values are expressed in (default 1920).
    /// </summary>
    public int BaseYear { get; set; } = LaborGoldCalculator.DefaultBaseYear;

    /// <summary>
    /// Gets or sets a value indicating whether to store the LG-adjusted gross, in millions,
    /// in the CriticRating field for sortability. Overwrites existing critic ratings.
    /// </summary>
    public bool UseCriticRatingField { get; set; } = false;

    /// <summary>
    /// Gets or sets a value indicating whether to store LG data in custom tags.
    /// </summary>
    public bool AddLaborGoldTags { get; set; } = true;

    /// <summary>
    /// Gets or sets the tag prefix (e.g., "LG" produces tags such as "LG:Gross:$1.09B").
    /// </summary>
    public string TagPrefix { get; set; } = LaborGoldTags.DefaultPrefix;

    /// <summary>
    /// Gets or sets a value indicating whether to append LG data to the movie overview.
    /// </summary>
    public bool AppendToOverview { get; set; } = false;

    /// <summary>
    /// Gets or sets the currency label shown in the overview line.
    /// Not on the config page, and not updated when <see cref="BaseYear"/> changes.
    /// </summary>
    public string CurrencyLabel { get; set; } = "1920 Gold-$";
}