// Plugin.cs
using System;
using System.Collections.Generic;
using Jellyfin.Plugin.LaborGoldIndex.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.LaborGoldIndex;

/// <summary>
/// The Labor-Gold Index plugin for Jellyfin.
/// Calculates Labor-Gold adjusted box office values for movies, as a sort key for the library.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>
    /// Display name of the plugin, also used as its scheduled task category.
    /// Keep in sync with <c>name</c> in build.yaml.
    /// </summary>
    public const string PluginName = "Labor-Gold Index";

    /// <summary>
    /// The plugin's unique id. Keep in sync with <c>guid</c> in build.yaml and
    /// <c>pluginUniqueId</c> in Configuration/configPage.html.
    /// </summary>
    public const string PluginGuid = "a1b2c3d4-e5f6-7890-abcd-ef1234567890";

    /// <summary>
    /// Manifest name of the embedded config page, after this class's namespace.
    /// Follows the file's location (Configuration/configPage.html).
    /// </summary>
    private const string ConfigPageResourceSuffix = ".Configuration.configPage.html";

    private static readonly Guid PluginId = Guid.Parse(PluginGuid);

    /// <summary>
    /// Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    public Plugin(
        IApplicationPaths applicationPaths,
        IXmlSerializer xmlSerializer)
    : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <inheritdoc />
    public override string Name => PluginName;

    /// <inheritdoc />
    public override string Description =>
    "Calculates Labor-Gold adjusted box office gross for movies: a personal " +
    "sort that converts box office revenue through a median-income-to-gold " +
    "ratio, anchored to a base year (1920 by default).";

    /// <inheritdoc />
    public override Guid Id => PluginId;

    /// <summary>
    /// Gets the current plugin instance.
    /// </summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = GetType().Namespace + ConfigPageResourceSuffix
            }
        };
    }
}
