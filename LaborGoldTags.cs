// LaborGoldTags.cs
using System.Linq;

namespace Jellyfin.Plugin.LaborGoldIndex;

/// <summary>
/// The tags this plugin writes to movies, such as <c>LG:Gross:$1.09B</c>: a prefix
/// (<see cref="Configuration.PluginConfiguration.TagPrefix"/>), a key and a value, joined by
/// <see cref="Separator"/>. The processor writes them; the Rankings endpoint reads them back.
/// </summary>
public static class LaborGoldTags
{
    /// <summary>
    /// Default tag prefix. Keep in sync with <c>defaultTagPrefix</c> in Configuration/configPage.html.
    /// </summary>
    public const string DefaultPrefix = "LG";

    /// <summary>Separator between the prefix, the key and the value.</summary>
    public const char Separator = ':';

    /// <summary>Key of the LG-adjusted gross tag (value such as <c>$1.09B</c>).</summary>
    public const string GrossKey = "Gross";

    /// <summary>Key of the LG-adjusted ROI tag (value such as <c>686%</c>).</summary>
    public const string RoiKey = "ROI";

    /// <summary>Key of the G(t) / G(base) ratio tag (value such as <c>0.728</c>).</summary>
    public const string RatioKey = "Ratio";

    /// <summary>Key of the G(t) tag: ounces of gold a median income bought in the release year (value such as <c>49.3</c>).</summary>
    public const string GoldOzKey = "GoldOz";

    /// <summary>Key of the tier tag (value such as <c>Monumental</c>).</summary>
    public const string TierKey = "Tier";

    /// <summary>
    /// Gets the prefix to write and read tags with: the configured one, or
    /// <see cref="DefaultPrefix"/> when it is blank.
    /// </summary>
    /// <param name="configured">The configured prefix.</param>
    /// <returns>The prefix to use.</returns>
    public static string PrefixOrDefault(string? configured) =>
        string.IsNullOrWhiteSpace(configured) ? DefaultPrefix : configured;

    /// <summary>
    /// Gets the start shared by every tag written with <paramref name="prefix"/>, such as <c>LG:</c>.
    /// </summary>
    /// <param name="prefix">The tag prefix.</param>
    /// <returns>The prefix followed by the separator.</returns>
    public static string AnyKeyStart(string prefix) => prefix + Separator;

    /// <summary>
    /// Gets the start of one kind of tag, such as <c>LG:Gross:</c>.
    /// </summary>
    /// <param name="prefix">The tag prefix.</param>
    /// <param name="key">The tag key, such as <see cref="GrossKey"/>.</param>
    /// <returns>The prefix and key, each followed by the separator.</returns>
    public static string KeyStart(string prefix, string key) => prefix + Separator + key + Separator;

    /// <summary>
    /// Builds a tag, such as <c>LG:Gross:$1.09B</c>.
    /// </summary>
    /// <param name="prefix">The tag prefix.</param>
    /// <param name="key">The tag key, such as <see cref="GrossKey"/>.</param>
    /// <param name="value">The tag value.</param>
    /// <returns>The tag.</returns>
    public static string Build(string prefix, string key, string value) => KeyStart(prefix, key) + value;

    /// <summary>
    /// Gets the value of a tag: the text after its last separator.
    /// </summary>
    /// <param name="tag">A tag written by <see cref="Build"/>.</param>
    /// <returns>The tag's value.</returns>
    public static string ValueOf(string tag) => tag.Split(Separator).Last();
}
