// ScheduledTasks/LaborGoldUpdateTask.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.LaborGoldIndex.Providers;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.LaborGoldIndex.ScheduledTasks;

/// <summary>
/// Scheduled task to calculate LG index for all movies in the library.
/// </summary>
public class LaborGoldUpdateTask : IScheduledTask
{
    /// <summary>
    /// Day of the default weekly trigger.
    /// </summary>
    private const DayOfWeek DefaultRunDay = DayOfWeek.Sunday;

    /// <summary>
    /// Time of day of the default weekly trigger (server local time).
    /// </summary>
    private static readonly TimeSpan DefaultRunTime = TimeSpan.FromHours(3);

    /// <summary>
    /// Pause after each movie, to go easy on the OMDb and TMDB APIs.
    /// </summary>
    private static readonly TimeSpan DelayBetweenMovies = TimeSpan.FromMilliseconds(500);

    private readonly ILibraryManager _libraryManager;
    private readonly LaborGoldProcessor _processor;
    private readonly ILogger<LaborGoldUpdateTask> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LaborGoldUpdateTask"/> class.
    /// </summary>
    public LaborGoldUpdateTask(
        ILibraryManager libraryManager,
        LaborGoldProcessor processor,
        ILogger<LaborGoldUpdateTask> logger)
    {
        _libraryManager = libraryManager;
        _processor = processor;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Name => "Calculate Labor-Gold Index";

    /// <inheritdoc />
    public string Description =>
    "Fetches box office data and calculates the Labor-Gold adjusted " +
    "gross for all movies in the library.";

    /// <inheritdoc />
    public string Category => Plugin.PluginName;

    /// <inheritdoc />
    public string Key => "LaborGoldIndexUpdate";

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        // Run weekly by default
        return new[]
        {
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.WeeklyTrigger,
                DayOfWeek = DefaultRunDay,
                TimeOfDayTicks = DefaultRunTime.Ticks
            }
        };
    }

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var movies = _libraryManager.GetItemList(new MediaBrowser.Controller.Entities.InternalItemsQuery
        {
            IncludeItemTypes = new[] { Jellyfin.Data.Enums.BaseItemKind.Movie },
            Recursive = true
        })
        .OfType<Movie>()
        .ToList();

        _logger.LogInformation("Starting Labor-Gold Index calculation for {Count} movies", movies.Count);

        int processed = 0;
        int updated = 0;

        for (int i = 0; i < movies.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var movie = movies[i];
            progress.Report((double)i / movies.Count * 100);

            try
            {
                var wasUpdated = await _processor.ProcessMovieAsync(movie, cancellationToken)
                    .ConfigureAwait(false);
                processed++;
                if (wasUpdated) updated++;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to process LG index for {Name}", movie.Name);
            }

            // Rate limiting: be kind to external APIs
            await Task.Delay(DelayBetweenMovies, cancellationToken).ConfigureAwait(false);
        }

        _logger.LogInformation(
            "Labor-Gold Index calculation complete. Processed: {Processed}, Updated: {Updated}",
            processed,
            updated);
        progress.Report(100);
    }
}
