// Golden-output harness: drives the real plugin code against real Jellyfin 10.11.3
// types with fake HTTP / library / paths, and dumps every observable output.
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jellyfin.Extensions.Json;
using Jellyfin.Plugin.LaborGoldIndex;
using Jellyfin.Plugin.LaborGoldIndex.Api;
using Jellyfin.Plugin.LaborGoldIndex.Configuration;
using Jellyfin.Plugin.LaborGoldIndex.Data;
using Jellyfin.Plugin.LaborGoldIndex.Providers;
using Jellyfin.Plugin.LaborGoldIndex.ScheduledTasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

var culture = args.Length > 0 ? args[0] : "en-US";
var outPath = args.Length > 1 ? args[1] : "out.txt";
var runTask = !(args.Length > 2 && args[2] == "notask");
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo(culture);
CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);

var o = new StringBuilder();
void P(string s) => o.AppendLine(s);
static string D(decimal? d) => d is null ? "null" : d.Value.ToString(CultureInfo.InvariantCulture);
static string Esc(string? s) => s is null ? "null" : JsonSerializer.Serialize(s);
static string Fmt(object? v) => v switch
{
    null => "null",
    string s => Esc(s),
    decimal d => D(d),
    float f => f.ToString("R", CultureInfo.InvariantCulture),
    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
    _ => v.ToString() ?? "null",
};
static string J(object? v) => JsonSerializer.Serialize(v, JsonDefaults.PascalCaseOptions);
static string R(ActionResult<object> r) => r.Result is ObjectResult or
    ? $"{or.StatusCode} {J(or.Value)}"
    : $"(value) {J(r.Value)}";

// ---------- fakes ----------
var tmp = Directory.CreateTempSubdirectory("lgharness").FullName;
var paths = Fake.Create<IApplicationPaths>((m, a) =>
    m.Name.StartsWith("get_", StringComparison.Ordinal) && m.ReturnType == typeof(string)
        ? tmp
        : throw new NotImplementedException("IApplicationPaths." + m.Name));
var xml = Fake.Create<IXmlSerializer>((m, a) => m.Name switch
{
    "DeserializeFromFile" => throw new FileNotFoundException("no config in harness"),
    "SerializeToFile" => null,
    _ => throw new NotImplementedException("IXmlSerializer." + m.Name),
});
var libItems = new List<BaseItem>();
var libCalls = new List<string>();
var library = Fake.Create<ILibraryManager>((m, a) =>
{
    switch (m.Name)
    {
        case "GetItemList":
            var q = (InternalItemsQuery)a![0]!;
            libCalls.Add($"GetItemList(types=[{string.Join(",", q.IncludeItemTypes)}], recursive={q.Recursive}, user={(q.User is null ? "null" : "set")}, overloadArgs={a.Length})");
            return (IReadOnlyList<BaseItem>)libItems.ToList();
        case "UpdateItemAsync":
            var it = (BaseItem)a![0]!;
            libCalls.Add($"UpdateItemAsync({it.Name}, parent={(a[1] is null ? "null" : "set")}, {a[2]})");
            return Task.CompletedTask;
        default:
            throw new NotImplementedException("ILibraryManager." + m.Name);
    }
});
var http = new FakeHttp();

// ---------- plugin ----------
var plugin = new Plugin(paths, xml);
P("# PLUGIN");
P($"Name={Esc(plugin.Name)}");
P($"Description={Esc(plugin.Description)}");
P($"Id={plugin.Id}");
foreach (var page in plugin.GetPages())
    P($"Page Name={Esc(page.Name)} Resource={page.EmbeddedResourcePath} EnableInMainMenu={page.EnableInMainMenu} DisplayName={Esc(page.DisplayName)} MenuIcon={Esc(page.MenuIcon)}");
var asm = typeof(Plugin).Assembly;
foreach (var n in asm.GetManifestResourceNames().OrderBy(x => x, StringComparer.Ordinal))
{
    using var s = asm.GetManifestResourceStream(n)!;
    P($"Resource {n} sha256={Convert.ToHexString(SHA256.HashData(s))}");
}
P($"DefaultBaseYear={LaborGoldCalculator.DefaultBaseYear}");

P("# CONFIG DEFAULTS");
var defaults = new PluginConfiguration();
foreach (var p in typeof(PluginConfiguration).GetProperties().OrderBy(p => p.Name, StringComparer.Ordinal))
    P($"{p.Name}={Fmt(p.GetValue(defaults))}");

// ---------- data sweep ----------
P("# DATA");
P($"GoldKeys count={GoldPriceData.Prices.Count} first={GoldPriceData.Prices.Keys.First()} last={GoldPriceData.Prices.Keys.Last()}");
P($"IncomeKeys count={MedianIncomeData.Incomes.Count} first={MedianIncomeData.Incomes.Keys.First()} last={MedianIncomeData.Incomes.Keys.Last()}");
int[] bases = { 1899, 1900, 1920, 1950, 1971, 2000 };
for (var y = 1890; y <= 2040; y++)
{
    var line = $"{y}: gold={D(GoldPriceData.GetPrice(y))} income={D(MedianIncomeData.GetIncome(y))} G={D(LaborGoldCalculator.GetGt(y))} ratioDefault={D(LaborGoldCalculator.GetLaborGoldRatio(y))}";
    foreach (var b in bases) line += $" r{b}={D(LaborGoldCalculator.GetLaborGoldRatio(y, b))}";
    P(line);
}

// ---------- calculator ----------
P("# CALCULATE");
string[] resultProps = { "Year", "BaseYear", "GoldOzBuyable", "BaseGoldOzBuyable", "LaborGoldRatio", "NominalBudget", "NominalGross", "AdjustedBudget", "AdjustedGross", "AdjustedProfit", "ReturnOnInvestment", "FormattedAdjustedGross" };
decimal[] budgets = { 0m, 1000m, 11_000_000m, 356_000_000m };
decimal[] grosses = { 0m, 1m, 999.5m, 1000m, 775_398_007m, 2_799_439_100m, 1_000_000_000_000m };
int[] years = { 1899, 1900, 1920, 1931, 1932, 1933, 1934, 1937, 1965, 1977, 1997, 2019, 2026, 2027, 2030, 2031 };
foreach (var b in new[] { 1920, 2000, 1899 })
foreach (var y in years)
foreach (var bu in budgets)
foreach (var g in grosses)
{
    var r = LaborGoldCalculator.Calculate(bu, g, y, b);
    var adj = LaborGoldCalculator.AdjustToLaborGold(g, y, b);
    P($"calc(b={D(bu)}, g={D(g)}, y={y}, base={b}) adj={D(adj)} => " + (r is null ? "null"
        : string.Join(" ", resultProps.Select(pn => $"{pn}={Fmt(typeof(LaborGoldResult).GetProperty(pn)!.GetValue(r))}"))));
}

P("# FORMAT");
foreach (var v in new[] { -5m, 0m, 0.4m, 0.5m, 1.5m, 2.5m, 999.49m, 999.5m, 1000m, 9999m, 999_999.94m, 999_999.95m, 1_000_000m, 1_049_999.99m, 999_999_999.94m, 999_999_999.95m, 1_000_000_000m, 2_995_000_000m, 1_000_000_000_000m, 79_000_000_000_000_000_000_000_000_000m })
    P($"FormattedAdjustedGross({D(v)})={new LaborGoldResult { AdjustedGross = v }.FormattedAdjustedGross}");

// ---------- processor ----------
var processor = new LaborGoldProcessor(new ListLogger<LaborGoldProcessor>(), http, library);

static string Omdb(string boxOffice) => $"{{\"Title\":\"x\",\"BoxOffice\":\"{boxOffice}\",\"Response\":\"True\"}}";
static string Tmdb(string budget, string revenue) => $"{{\"id\":1,\"budget\":{budget},\"revenue\":{revenue}}}";
http.Omdb["tt0076759"] = (HttpStatusCode.OK, Omdb("$460,998,507"));
http.Tmdb["11"] = (HttpStatusCode.OK, Tmdb("11000000", "775398007"));
http.Omdb["tt4154796"] = (HttpStatusCode.OK, Omdb("$858,373,000"));
http.Tmdb["299534"] = (HttpStatusCode.OK, Tmdb("356000000", "2799439100"));
http.Omdb["tt0029583"] = (HttpStatusCode.OK, Omdb("$184,925,486"));
http.Tmdb["408"] = (HttpStatusCode.OK, Tmdb("1488423", "184925486"));
http.Omdb["tt0000004"] = (HttpStatusCode.OK, Omdb("N/A"));
http.Tmdb["4"] = (HttpStatusCode.OK, Tmdb("0", "0"));
http.Omdb["tt0000005"] = (HttpStatusCode.OK, Omdb("$1,000,000"));
http.Tmdb["5"] = (HttpStatusCode.OK, Tmdb("1", "1000000"));
http.Tmdb["6"] = (HttpStatusCode.OK, Tmdb("50000000", "500000000"));
http.Tmdb["7"] = (HttpStatusCode.OK, Tmdb("1", "100000000"));
http.Tmdb["8"] = (HttpStatusCode.OK, Tmdb("1", "100000000"));
http.Omdb["tt0000009"] = (HttpStatusCode.OK, Omdb("$12,345"));
http.Omdb["tt0059742"] = (HttpStatusCode.OK, Omdb("$163,214,286"));
http.Omdb["tt0120338"] = (HttpStatusCode.OK, Omdb("$674,292,608"));
http.Tmdb["597"] = (HttpStatusCode.OK, Tmdb("200000000", "2264162353"));
http.Tmdb["12"] = (HttpStatusCode.OK, Tmdb("18000000", "538375067"));
http.Omdb["tt0000013"] = (HttpStatusCode.Unauthorized, "{\"Response\":\"False\",\"Error\":\"Invalid API key!\"}");
http.Tmdb["13"] = (HttpStatusCode.OK, Tmdb("5000000", "50000000"));
http.Omdb["tt0000014"] = (HttpStatusCode.OK, Omdb("$20,000,000"));
http.Tmdb["14"] = (HttpStatusCode.OK, Tmdb("null", "30000000"));
http.Tmdb["15"] = (HttpStatusCode.OK, Tmdb("500000", "10000000"));
http.Tmdb["16"] = (HttpStatusCode.OK, Tmdb("1", "1000000000000"));
string[] boundaries = { "3000000000", "2999999999.99", "1000000000", "999999999.99", "500000000", "499999999.99", "100000000", "99999999.99", "50000000", "49999999.99", "10000000", "9999999.99", "999999999.95", "999999.95", "999.5" };
for (var i = 0; i < boundaries.Length; i++) http.Tmdb[$"9{i:00}"] = (HttpStatusCode.OK, Tmdb("1", boundaries[i]));

List<Movie> MakeMovies()
{
    Movie M(string name, int? year, string? imdb, string? tmdb, string? overview, string[]? tags, float? critic = null)
    {
        var m = new Movie { Name = name, ProductionYear = year, Overview = overview!, Tags = tags!, CriticRating = critic };
        if (imdb is not null) m.ProviderIds["Imdb"] = imdb;
        if (tmdb is not null) m.ProviderIds["Tmdb"] = tmdb;
        return m;
    }

    var list = new List<Movie>
    {
        M("StarWars", 1977, "tt0076759", "11", "A long time ago in a galaxy far, far away.", new[] { "Favorites", "LG:Gross:$9.99B", "LGX:keep", ":odd", "X:Tier:Old" }, 93f),
        M("Endgame", 2019, "tt4154796", "299534", "The Avengers assemble.", Array.Empty<string>(), 94f),
        M("SnowWhite", 1937, "tt0029583", "408", "Classic.", new[] { "LG:Tier:Epic" }, 98f),
        M("Indie", 2005, "tt0000004", "4", "x", Array.Empty<string>()),
        M("NoYear", null, "tt0000005", "5", "x", Array.Empty<string>()),
        M("Future", 2028, null, "6", "Soon.", Array.Empty<string>()),
        M("FarFuture", 2035, null, "7", "Later.", Array.Empty<string>()),
        M("Ancient", 1895, null, "8", "Old.", Array.Empty<string>()),
        M("Tiny", 1950, "tt0000009", null, "Small.", Array.Empty<string>()),
        M("SoundOfMusic", 1965, "tt0059742", null, "Hills.", Array.Empty<string>()),
        M("Titanic", 1997, "tt0120338", "597", "", Array.Empty<string>(), 88f),
        M("NullTags", 1980, null, "12", "Tags are null.", null),
        M("OmdbFails", 1990, "tt0000013", "13", "x", Array.Empty<string>()),
        M("TmdbNullBudget", 2000, "tt0000014", "14", "x", Array.Empty<string>()),
        M("GapYear", 1932, null, "15", "Depression era.", Array.Empty<string>()),
        M("Huge", 2010, null, "16", "Big.", Array.Empty<string>()),
        M("SuffixAlready", 1977, "tt0076759", "11", "Plot.\n\n🪙 Labor-Gold Index (1920 Gold-$): Gross $1.00B", Array.Empty<string>()),
    };
    for (var i = 0; i < boundaries.Length; i++) list.Add(M($"Edge{boundaries[i]}", 1920, null, $"9{i:00}", "Edge.", Array.Empty<string>()));
    return list;
}

string State(Movie m) =>
    $"tags=[{(m.Tags is null ? "null" : string.Join(" | ", m.Tags))}] critic={Fmt(m.CriticRating)} overview={Esc(m.Overview)}";

PluginConfiguration Cfg(params (string Key, object Value)[] values)
{
    var c = new PluginConfiguration();
    foreach (var (k, v) in values)
    {
        var p = typeof(PluginConfiguration).GetProperty(k) ?? throw new InvalidOperationException("missing config property " + k);
        p.SetValue(c, v);
    }

    return c;
}

var keys = new[] { ("OmdbApiKey", (object)"OMDBKEY"), ("TmdbApiKey", (object)"TMDBKEY") };
var scenarios = new (string Name, PluginConfiguration Config)[]
{
    ("S1 defaults+keys", Cfg(keys)),
    ("S2 all-on", Cfg(keys.Concat(new[] { ("UseCriticRatingField", (object)true), ("AppendToOverview", (object)true) }).ToArray())),
    ("S3 omdb-only all-on", Cfg(("OmdbApiKey", "OMDBKEY"), ("UseCriticRatingField", true), ("AppendToOverview", true))),
    ("S4 tmdb-only base2000 all-on", Cfg(("TmdbApiKey", "TMDBKEY"), ("BaseYear", 2000), ("UseCriticRatingField", true), ("AppendToOverview", true))),
    ("S5 tags-off prefix X", Cfg(keys.Concat(new[] { ("AddLaborGoldTags", (object)false), ("UseCriticRatingField", (object)true), ("AppendToOverview", (object)true), ("TagPrefix", (object)"X") }).ToArray())),
    ("S6 empty prefix", Cfg(keys.Concat(new[] { ("TagPrefix", (object)"") }).ToArray())),
    ("S7 no keys all-on", Cfg(("UseCriticRatingField", true), ("AppendToOverview", true))),
    ("S8 prefix LG:", Cfg(keys.Concat(new[] { ("TagPrefix", (object)"LG:") }).ToArray())),
    ("S9 base1971 overview", Cfg(keys.Concat(new[] { ("BaseYear", (object)1971), ("AppendToOverview", (object)true) }).ToArray())),
};

var controller = new LaborGoldController(library);
foreach (var (name, cfg) in scenarios)
{
    plugin.UpdateConfiguration(cfg);
    var movies = MakeMovies();
    for (var pass = 1; pass <= 2; pass++)
    {
        P($"# PROCESS {name} pass {pass}");
        LogSink.Lines.Clear(); http.Log.Clear(); libCalls.Clear();
        foreach (var m in movies)
        {
            var updated = await processor.ProcessMovieAsync(m, CancellationToken.None);
            P($"{m.Name}: updated={updated} {State(m)}");
        }

        P("## http"); http.Log.ForEach(l => P("  " + l));
        P("## library"); libCalls.ForEach(l => P("  " + l));
        P("## log"); LogSink.Lines.ForEach(l => P("  " + l));
    }

    P($"# RANKINGS after {name}");
    libItems.Clear(); libItems.AddRange(movies);
    libCalls.Clear();
    foreach (var limit in new[] { 50, 3, 0 }) P($"limit={limit}: {R(controller.GetRankings(limit))}");
    libCalls.ForEach(l => P("  " + l));
}

// ---------- controller ----------
plugin.UpdateConfiguration(Cfg(keys.Concat(new[] { ("BaseYear", (object)1971) }).ToArray()));
P("# API Calculate (configured BaseYear=1971)");
foreach (var (n, y, b) in new (decimal, int, int)[] { (2_800_000_000m, 2019, 1920), (1m, 1920, 1920), (1000m, 1899, 1920), (1000m, 1920, 1899), (775_398_007m, 1977, 1920), (100m, 2028, 2000), (5m, 2035, 1920), (-10m, 1950, 1971) })
    P($"Calculate({D(n)}, {y}, {b}) => {R(controller.Calculate(n, y, b))}");
P($"Calculate(2800000000, 2019, <omitted>) => {R(controller.Calculate(2_800_000_000m, 2019))}");
P("# API Index/{year} (configured BaseYear=1971)");
for (var y = 1890; y <= 2040; y++) P($"Index/{y} => {R(controller.GetIndex(y))}");
P("# API Index");
P(R(controller.GetFullIndex()));

// ---------- task ----------
var task = new LaborGoldUpdateTask(library, processor, new ListLogger<LaborGoldUpdateTask>());
P("# TASK");
P($"Name={Esc(task.Name)} Key={Esc(task.Key)} Category={Esc(task.Category)} Description={Esc(task.Description)}");
foreach (var t in task.GetDefaultTriggers())
    P($"Trigger Type={t.Type} Day={t.DayOfWeek} TimeOfDayTicks={t.TimeOfDayTicks} Interval={t.IntervalTicks} MaxRuntime={t.MaxRuntimeTicks}");
if (runTask)
{
    plugin.UpdateConfiguration(scenarios[1].Config);
    var taskMovies = MakeMovies().Take(4).ToList();
    libItems.Clear(); libItems.AddRange(taskMovies); libCalls.Clear(); LogSink.Lines.Clear(); http.Log.Clear();
    var progressValues = new List<double>();
    var sw = System.Diagnostics.Stopwatch.StartNew();
    await task.ExecuteAsync(new SyncProgress(progressValues.Add), CancellationToken.None);
    P($"elapsed>=1.9s:{sw.Elapsed.TotalSeconds >= 1.9}");
    P("progress=" + string.Join(",", progressValues.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
    foreach (var m in taskMovies) P($"{m.Name}: {State(m)}");
    P("## library"); libCalls.ForEach(l => P("  " + l));
    P("## log"); LogSink.Lines.ForEach(l => P("  " + l));
}

File.WriteAllText(outPath, o.ToString());
Console.WriteLine($"wrote {outPath} ({o.Length} chars)");

// ---------- helper types ----------
public class Fake : DispatchProxy
{
    public Func<MethodInfo, object?[]?, object?> Handler = null!;

    public static T Create<T>(Func<MethodInfo, object?[]?, object?> handler)
        where T : class
    {
        var proxy = DispatchProxy.Create<T, Fake>();
        ((Fake)(object)proxy).Handler = handler;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
}

public sealed class FakeHttp : IHttpClientFactory
{
    public readonly List<string> Log = new();
    public readonly Dictionary<string, (HttpStatusCode Code, string Body)> Omdb = new();
    public readonly Dictionary<string, (HttpStatusCode Code, string Body)> Tmdb = new();

    public HttpClient CreateClient(string name)
    {
        Log.Add($"CreateClient({JsonSerializer.Serialize(name)})");
        return new HttpClient(new Handler(this));
    }

    private sealed class Handler(FakeHttp f) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var uri = req.RequestUri!;
            f.Log.Add($"{req.Method} {uri.OriginalString} UA=[{req.Headers.UserAgent}]");
            (HttpStatusCode Code, string Body) r = (HttpStatusCode.NotFound, "{}");
            if (uri.Host == "www.omdbapi.com")
            {
                var id = System.Web.HttpUtility.ParseQueryString(uri.Query)["i"];
                if (id is not null && f.Omdb.TryGetValue(id, out var x)) r = x;
            }
            else if (uri.Host == "api.themoviedb.org")
            {
                if (f.Tmdb.TryGetValue(uri.Segments.Last(), out var x)) r = x;
            }

            return Task.FromResult(new HttpResponseMessage(r.Code) { Content = new StringContent(r.Body) });
        }
    }
}

public static class LogSink
{
    public static readonly List<string> Lines = new();
}

public sealed class ListLogger<T> : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => LogSink.Lines.Add($"{logLevel}: {formatter(state, exception)}{(exception is null ? string.Empty : $" [{exception.GetType().Name}: {exception.Message}]")}");
}

public sealed class SyncProgress(Action<double> report) : IProgress<double>
{
    public void Report(double value) => report(value);
}
