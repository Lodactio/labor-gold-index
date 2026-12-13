# 🪙 Labor-Gold Index — Jellyfin Plugin

**A personal sort for a movie library: box office gross run through one median-income-to-gold ratio, so films from different decades share a scale.**

> **Scope:** This is my personal sort for my own library. It isn't an evaluation of, or a statement about, inflation or any other economic metric.

The Labor-Gold Index plugin converts the box office gross of every movie in your Jellyfin library into "labor-gold dollars": nominal dollars scaled by how much gold a median income bought in the release year, compared with a base year (1920 by default). Instead of asking "how much money did this film make," it asks: **how much labor-gold did audiences exchange to see it?**

---

## Why This Exists

Sorted by nominal box office, a library's top rows are mostly recent films. I wanted one number that puts films from different decades on a common scale for browsing, so this plugin runs every gross through a single ratio:

> **G(t) = MedianIncome(t) ÷ GoldPrice(t)**

For any year *t*, G(t) is how many troy ounces of gold a median household's income could buy. A film's gross is scaled by G(release year) ÷ G(base year), which gives an amount in base-year labor-gold dollars. It's a yardstick I picked because I like how it orders my library, not a measure of inflation or of what a dollar was really worth.

---

## Features

- **LG Calculation** — The *Calculate Labor-Gold Index* scheduled task fetches box office data (via OMDB and/or TMDB APIs) for every movie in your library and calculates its LG-adjusted gross, budget and ROI
- **Tier Tagging** — Tags movies with their LG tier (Legendary, Monumental, Epic, Blockbuster, Hit, Success, Modest) and LG values for browsing and filtering
- **Sorting** — Optionally stores the LG-adjusted gross (in millions) in the Critic Rating field, so Jellyfin's built-in Critic Rating sort orders your library by it
- **Overview Annotation** — Optionally appends a 🪙 summary line to each movie's description showing LG-adjusted gross, budget, and ROI
- **REST API** — Query the LG index for any year, calculate arbitrary conversions, and pull ranked movie lists via the plugin's API endpoints
- **Live Calculator** — Built-in calculator on the plugin config page for ad-hoc conversions
- **Scheduled Updates** — The task recalculates the whole library weekly (Sundays at 03:00 server time by default; the schedule is configurable)
- **Historical Data 1900–2026** — Built-in gold price and median income datasets; years between data points are linearly interpolated

---

## LG Tier System

| Tier | LG-Adjusted Gross | What It Means |
|---|---|---|
| 🏆 Legendary | $3B+ | Generational cultural event |
| ⭐ Monumental | $1B – $3B | Defined an era of filmmaking |
| 🎬 Epic | $500M – $1B | Massive cultural footprint |
| 🎥 Blockbuster | $100M – $500M | Major commercial force |
| 🎞️ Hit | $50M – $100M | Significant studio success |
| ✅ Success | $10M – $50M | Solid performer |
| 📽️ Modest | < $10M | Indie / limited release |

Amounts are in base-year labor-gold dollars, and each tier starts at its lower bound: exactly $1B is Monumental. With a different base year, the same film can land in a different tier.

---

## Installation

### From the Plugin Repository

1. In Jellyfin, open the plugin repositories settings (**Dashboard → Plugins**, then **Repositories**) and add a repository with this URL:
   ```
   https://raw.githubusercontent.com/Lodactio/labor-gold-index/main/manifest.json
   ```
2. Install **Labor-Gold Index** from the catalog (category *Metadata*)
3. Restart Jellyfin

Jellyfin then offers new versions as updates. Releases from v1.1.0 on include the zip the repository points to.

### Manual Install

1. Download the latest `Jellyfin.Plugin.LaborGoldIndex.dll` from [Releases](../../releases)
2. Place it in a `LaborGoldIndex` folder inside the `plugins` folder of your Jellyfin data directory, for example:
   - **Linux (Debian/Ubuntu package):** `/var/lib/jellyfin/plugins/LaborGoldIndex/`
   - **Linux (run as your own user):** `~/.local/share/jellyfin/plugins/LaborGoldIndex/`
   - **Docker (official image):** `/config/plugins/LaborGoldIndex/`
   - **Windows:** `%LOCALAPPDATA%\jellyfin\plugins\LaborGoldIndex\` (installed as a service: `%ProgramData%\Jellyfin\Server\plugins\LaborGoldIndex\`)
3. Restart Jellyfin

### Build from Source

Requires [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```bash
git clone https://github.com/Lodactio/labor-gold-index.git
cd labor-gold-index
dotnet publish -c Release
```

The built DLL will be in `bin/Release/net9.0/publish/`. Copy `Jellyfin.Plugin.LaborGoldIndex.dll` to your plugin directory and restart Jellyfin.

---

## Configuration

After installing, go to **Dashboard → Plugins → Labor-Gold Index** in Jellyfin.

### API Keys

| Key | Required | Source |
|---|---|---|
| **OMDB API Key** | Recommended | Free at [omdbapi.com/apikey.aspx](https://www.omdbapi.com/apikey.aspx) (1,000 req/day) — provides U.S. domestic gross, no budgets |
| **TMDB API Key** | Recommended | Free at [themoviedb.org](https://www.themoviedb.org/settings/api) — provides worldwide gross + budgets. Use the **API Key**, not the Read Access Token |

At least one API key is needed for the plugin to fetch box office data. TMDB is recommended for the most complete data. When both keys are set, the plugin keeps the larger gross of the two (normally TMDB's worldwide figure) and TMDB's budget. With only an OMDB key there is no budget, so there's no ROI.

OMDB is looked up by the movie's IMDb id and TMDB by its TMDB id. Movies with no box office data, no production year, or a year outside 1900–2030 are skipped.

### Settings

| Setting | Default | Description |
|---|---|---|
| **Base Year** | 1920 | Year whose labor-gold dollars the adjusted amounts are expressed in. The config page offers 1900, 1920, 1950, 1971 and 2000 |
| **Add LG Tags** | ✅ On | Adds the [tags](#tags) below, like `LG:Gross:$1.09B` and `LG:Tier:Monumental`. The Rankings endpoint reads them. Turning this off leaves existing tags in place |
| **Tag Prefix** | `LG` | Prefix for generated tags (blank means `LG`). Each run first removes every tag that starts with the prefix and `:`, so after changing the prefix, tags with the old one stay until you remove them |
| **Use Critic Rating** | ❌ Off | Stores the LG-adjusted gross in millions (`$1.09B` → `1088.6`) in the Critic Rating field for sorting. ⚠️ Overwrites existing critic ratings, and turning it off doesn't restore them |
| **Append to Overview** | ❌ Off | Adds a 🪙 summary line to movie descriptions (see below). Movies with an empty description are left alone |

The overview line looks like this, labeled with the base year (Budget and ROI appear only when a budget is known). Later runs replace it rather than adding another:

```
🪙 Labor-Gold Index (1920 Gold-$): Gross $1.09B | Budget $15.4M | ROI 6949%
```

### Running the Calculation

Nothing is calculated until the **Calculate Labor-Gold Index** task runs. It runs weekly, on Sundays at 03:00 server time, by default. To run it now or change its schedule, go to **Dashboard → Scheduled Tasks → Labor-Gold Index**. Run it again after changing settings. It waits half a second between movies to go easy on the APIs, so 1,000 movies take at least 8 minutes.

### Tags

With **Add LG Tags** on, each movie gets these tags (*Star Wars*, 1977, with default settings and both API keys):

| Tag | Example | Meaning |
|---|---|---|
| `LG:Gross:` | `LG:Gross:$1.09B` | LG-adjusted gross in base-year dollars, shortened: `$1.09B`, `$93.6M`, `$17K`, `$950` |
| `LG:ROI:` | `LG:ROI:6949%` | (gross − budget) ÷ budget × 100. Both are scaled by the same ratio, so this equals the nominal ROI. Only added when a budget is known |
| `LG:Ratio:` | `LG:Ratio:1.404` | G(release year) ÷ G(base year): the factor the gross was scaled by |
| `LG:GoldOz:` | `LG:GoldOz:95.1` | G(release year): troy ounces of gold a median household income bought that year |
| `LG:Tier:` | `LG:Tier:Monumental` | The film's [tier](#lg-tier-system) |

Numbers in tags, the overview line and the API's `Interpretation` text are written the same way on every server, whatever its locale.

---

## API Endpoints

All endpoints require authentication (any signed-in user).

| Endpoint | Description |
|---|---|
| `GET /LaborGold/Calculate?nominalValue=X&year=Y&baseYear=Z` | Convert any dollar amount through the LG index. `baseYear` defaults to the configured Base Year. Returns 400 if either year has no data |
| `GET /LaborGold/Index/{year}` | Get LG index data for a specific year (income, gold price, oz buyable, `LaborGoldRatio` to the configured Base Year, `LaborGoldRatio1920` to 1920, era). Returns 404 if the year has no data |
| `GET /LaborGold/Index` | Full historical index table: one row per data-point year (1900–2026) with income, gold price, oz buyable and `Ratio` to the configured Base Year |
| `GET /LaborGold/Rankings?limit=50` | Movies that have an LG Gross tag, highest LG-adjusted gross first. The gross is read from the tag, so amounts that display the same (`$1.09B`) tie, and **Use Critic Rating**, when on, breaks the tie. The list is empty if tags were never added. It covers every library, whichever user asks |

### Example

With the default Base Year (1920):

```
GET /LaborGold/Calculate?nominalValue=2800000000&year=2019

{
  "NominalValue": 2800000000,
  "Year": 2019,
  "BaseYear": 1920,
  "GoldOzBuyableInYear": 49.334338647134855665661352865,
  "GoldOzBuyableInBaseYear": 67.731011127237542331881954523,
  "LaborGoldRatio": 0.7283862713116267618637286884,
  "AdjustedValue": 2039481559.6725549332184403275,
  "Interpretation": "$2,800,000,000 in 2019 = $2,039,481,560 in 1920 labor-gold dollars"
}
```

---

## The Math

The core formula is simple:

```
G(t) = MedianIncome(t) / GoldPrice(t)
```

G(t) = how many troy ounces of gold a median household could buy in year *t*.

To convert a nominal dollar value:

```
AdjustedValue = NominalValue × ( G(releaseYear) / G(baseYear) )
```

When `G(t) / G(base) > 1.0`, a median income bought more gold that year than in the base year, so the amount is scaled up. When it's `< 1.0`, it's scaled down.

Budgets and profits are converted the same way. Years between data points are linearly interpolated, and 2027–2030 reuse the 2026 values. Years before 1900 or after 2030 have no data.

### Why Gold?

Gold has a single, continuous dollar price from 1900 to today, which makes it a convenient common denominator for a sort key. Using it is a choice of yardstick, not a claim about value.

### Why Median Income?

It's a simple stand-in for what a *typical* household earned, and there's a usable series back to 1900.

---

## Data Sources

- **Gold Prices:** World Gold Council, LBMA, Kitco historical data. The table uses the official U.S. price: $20.67/oz through 1933 and $35.00/oz from 1934 through 1967. From 1968 on it uses market averages.
- **Median Income:** U.S. Census Bureau, Historical Statistics of the United States, FRED. Pre-1950 figures are estimates based on BLS and NBER data.
- **Box Office:** OMDB API and/or TMDB API (user-provided keys).

---

## Customizing

Tunables sit at the top of the file that uses them:

| What | Where |
|---|---|
| Tier names and thresholds | `Tiers`, `LowestTier` in `Providers/LaborGoldProcessor.cs` (also update the tier tables here and in `Configuration/configPage.html`) |
| Critic Rating unit (millions), overview line marker, OMDB/TMDB URLs and fields | `Providers/LaborGoldProcessor.cs` |
| Number formats (`$1.09B`, `686%`, `0.728`, `49.3`) | `Data/LaborGoldFormat.cs` |
| Tag prefix default, separator and keys | `LaborGoldTags.cs` |
| Default base year | `DefaultBaseYear` in `Data/LaborGoldCalculator.cs` |
| Supported years (1900–2030) | `Data/YearSeries.cs` |
| Gold prices and median incomes | `Data/GoldPriceData.cs`, `Data/MedianIncomeData.cs` |
| Default schedule, pause between movies | `ScheduledTasks/LaborGoldUpdateTask.cs` |
| Era labels, Rankings default limit | `Api/LaborGoldController.cs` |
| Config page colors and spacing, calculator decimals | `<style>` block and `LaborGoldConfig` in `Configuration/configPage.html` |
| Plugin name, GUID, version, Jellyfin version | `Plugin.cs`, `Jellyfin.Plugin.LaborGoldIndex.csproj`, `build.yaml` |

Some values are repeated where they can't be shared, such as in the config page and `build.yaml`. A "keep in sync" comment next to each one names the other copies.

---

## Compatibility

- **Jellyfin:** 10.11 (built against 10.11.3)
- **Framework:** .NET 9.0
- **Plugin Version:** 1.1.0

---

## License

See [LICENSE](LICENSE).
