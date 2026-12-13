# Code review, December 2026

This review covers `main` at `7b4368c` and the v1.0.0 release DLL. The changes it describes were made on the branch `claude/keen-pasteur-yliyl5`, one commit per change, so any fix can be dropped before merging (see [Commits](#2-commits)). Scope: code and docs only. The sort's method and data are a personal choice, so this review doesn't evaluate them.

## 1. The source on `main` wasn't what the v1.0.0 release was built from

The source on `main` didn't compile against Jellyfin 10.11.3 (4 errors), and the release DLL had been built from different code:

| | `main` source | v1.0.0 release DLL (this branch) |
|---|---|---|
| Per-movie work | `ICustomMetadataProvider<Movie>`, run through `RefreshSingleItem` | `LaborGoldProcessor` singleton, run by the scheduled task only |
| Critic Rating | log-scale 0–100 score | LG-adjusted gross in millions |
| Service registration | none | `PluginServiceRegistrator` |
| Config page | not embedded, so the settings page couldn't load | embedded |

The source now matches the release. The rebuilt DLL is the same size as the release asset (60,416 bytes) and decompiles identically. **The fixes below are not in any release yet.** To ship them, bump `PluginVersion` (csproj) and `version` (build.yaml), add a changelog entry and publish a new DLL.

## 2. Commits

| Commit | What | Notes |
|---|---|---|
| `0befd2d` | Restore source to match the v1.0.0 release | Verified against the decompiled DLL |
| `f4da432` | `.gitignore` for `bin/` and `obj/` | |
| `69a2fd5` | Tunables to the top of their files; shared constants in shared files | No behavior change (golden-output harness, en-US + de-DE) |
| `d881319` | Docs match the code; reframed as a personal sort with a scope note | Text only |
| `f087bfb` | ROI tag only when a budget is known | Was `LG:ROI:0%` |
| `c21e88f` | Overview label follows Base Year; `CurrencyLabel` setting removed | Was always "1920 Gold-$". Old config files still load |
| `66c6621` | Tags, overview and API text in the invariant culture | A German-locale server wrote `$1,09B` |
| `700b6dd` | Rankings sorted by LG gross | Was sorted by Critic Rating. Needs `66c6621` |
| `bfabc33` | API defaults to the configured base year | Index endpoints gain `BaseYear` and `LaborGoldRatio`; `LaborGoldRatio1920` kept |
| `ec48da4` | `$1000.0M` → `$1.00B` rollover | Same function as `66c6621` |
| `933d3e0` | **Data change:** gold $20.67 for 1931–1933 | Was interpolated ($24.25 / $27.84 / $31.42). Raises 1931–33 films 17–52%. Drop it if you prefer the old values |
| `e2f14c3` | Blank Tag Prefix means "LG" | Blank wrote `:Gross:` tags and deleted any tag starting with `:` |
| `d8af07c` | Calculator shows errors | It used to leave the previous result on screen |

Each fix reverts cleanly on its own (`git revert <sha>`), with two exceptions. `66c6621` conflicts because `700b6dd` and `ec48da4` build on it, so drop those too. `700b6dd` touches lines next to `bfabc33` and `e2f14c3` in the README and controller, so its revert needs a small manual merge.

## 3. Magic numbers and strings

The README's [Customizing](../README.md#customizing) section is the short version of this inventory.

### Moved or shared

| Value | Was | Now |
|---|---|---|
| Plugin name `"Labor-Gold Index"` | 3 places (Name, task Category, build.yaml) | `Plugin.PluginName` (+ sync comment in build.yaml) |
| Plugin GUID | Plugin.cs, build.yaml, configPage.html | `Plugin.PluginGuid` (+ sync comments in the other two) |
| Config page resource name | inline in `GetPages` | `ConfigPageResourceSuffix` at top of Plugin.cs |
| Default base year `1920` | config default, Calculate default, JS (×2) | `LaborGoldCalculator.DefaultBaseYear`; JS `LaborGoldConfig.defaultBaseYear` |
| Tag prefix `"LG"`, `:` separator, tag keys | string interpolation in processor and controller | `LaborGoldTags.cs` (`DefaultPrefix`, `Separator`, `GrossKey`…, `Build`, `KeyStart`, `ValueOf`) |
| `$1.09B` formatter (B/M/K thresholds, F2/F1/F0) | copied in `LaborGoldResult` and processor | `Data/LaborGoldFormat.cs` (`CurrencyUnits`) |
| ROI / ratio / gold-oz precision (F0 / F3 / F1) | inline in tag code | `LaborGoldFormat.PercentFormat`, `RatioFormat`, `GoldOzFormat` (+ JS `ratioDecimals`, `goldOzDecimals`) |
| Data range `1900`–`2030` and interpolation | duplicated in both data classes | `Data/YearSeries.cs` (`MinYear`, `MaxYear`, `Lookup`) |
| Tier thresholds and names | `switch` in processor | `Tiers` + `LowestTier` at top of processor |
| Critic Rating unit `1_000_000m` | inline | `CriticRatingUnit` |
| Overview marker `"\n\n🪙 Labor-Gold Index"` | written twice (write + split), had to match | `OverviewMarker` |
| Overview label `"1920 Gold-$"` | config default | `CurrencyLabelFormat = "{0} Gold-$"` (`c21e88f`) |
| OMDb/TMDB URLs and JSON field names | inline | `OmdbUrlFormat`, `OmdbBoxOfficeField`, `TmdbUrlFormat`, `TmdbBudgetField`, `TmdbRevenueField` |
| Rankings default limit `50` | parameter default | `DefaultRankingsLimit` |
| Era thresholds and labels | `switch` in controller | `Eras` + `LatestEra` |
| `LaborGoldRatio1920`'s base year | implicit default | `LaborGoldRatio1920BaseYear` (`bfabc33`) |
| Weekly trigger (Sunday 03:00), 500 ms delay | inline | `DefaultRunDay`, `DefaultRunTime`, `DelayBetweenMovies` |
| Plugin version, Jellyfin version | repeated in csproj | `PluginVersion`, `JellyfinVersion` properties |
| Config page colors and spacing | inline `style=` attributes | `<style>` block with CSS variables |

### Left inline on purpose

- `100m` in the ROI formula and the `"%"` suffix: the arithmetic of a percentage, not a setting.
- `.Replace("$", "").Replace(",", "")` in OMDb parsing: OMDb's format, not something to tune.
- The task's `Key` (`"LaborGoldIndexUpdate"`), `Name` and `Description`. The key must never change, because Jellyfin stores your custom triggers under it.
- Log message templates, Jellyfin enum values (`BaseItemKind.Movie`, `ItemUpdateType.MetadataEdit`) and API routes.
- Config page content: base-year dropdown options and labels, calculator placeholders (2800000000 / 2019) and UI text. The `placeholder="LG"` and the "(Default — …)" option label repeat defaults; the JS sync comment names them.
- The data tables, which are data rather than tunables.

### Values kept in sync by hand

build.yaml and the config page can't read C# constants, so each copy carries a comment naming the others:
- name and GUID (Plugin.cs ↔ build.yaml ↔ configPage.html)
- version and framework (csproj ↔ build.yaml)
- default base year and default prefix (C# ↔ configPage.html)
- ratio and gold-oz decimals (LaborGoldFormat ↔ configPage.html)
- tier thresholds (processor ↔ README ↔ configPage.html tables)

## 4. Recommendations (not done)

Highest value first:

1. **Calculate when movies are added.** Nothing happens until the weekly task runs, so new movies get no tags for up to a week. An `ILibraryManager.ItemAdded`/`ItemUpdated` hook, or an `ICustomMetadataProvider` that calls the processor, would fix that. It would need care to avoid API storms during big scans.
2. **Skip the save when nothing changed.** `UpdateItemAsync` runs for every movie on every run, even when the tags are identical. That's a weekly database write per movie (and NFO rewrite if NFO saving is on).
3. **Respect locks.** The processor edits Tags and Overview even on items with "Lock this item" or locked fields set. Check `item.IsLocked` and `item.LockedFields` (Tags, Overview) first.
4. **Rankings ignores library permissions.** Any signed-in user sees every movie on the server. Pass the user to `InternalItemsQuery`, or mark the endpoint admin-only.
5. **TMDB parsing is brittle.** `GetDecimal()` throws if `budget` or `revenue` isn't a number, and the catch then discards the whole TMDB result, revenue included. Check `ValueKind == JsonValueKind.Number` per field.
6. **Escape API keys in URLs** (`Uri.EscapeDataString`). A key with `&` or `#` breaks the request.
7. **Use the named client** `NamedClient.Default` instead of `CreateClient()`. It picks up Jellyfin's configured user agent and handlers.
8. **Orphaned values:** changing the prefix or turning tags off leaves old tags, and turning Critic Rating off leaves the LG values. These are now documented; a "clean up" button or task option would remove them.
9. **GUID** `a1b2c3d4-e5f6-7890-abcd-ef1234567890` looks like a placeholder and could collide with another plugin that kept the same template value. A real GUID is safer before wider distribution. Jellyfin tracks the plugin by GUID, so treat changing it like a reinstall.
10. **Data upkeep (not a method comment):** median income 2023–2024 repeat the 2022 figure (74,580), and the 2025–2026 values are round numbers (gold 4,800 / 5,000, income 76,000 / 78,000). They're worth refreshing when final figures are out.
11. **Display vs tier rounding:** tiers use the unrounded amount, so $2,999,999,999.99 reads "$3.00B" but is Monumental. Tier on the displayed value if you'd rather they always agree.
12. **Era labels:** "Classical Gold Standard" runs to 1933 and "Bretton Woods (Fixed $35/oz)" covers 1934–1971, although Bretton Woods dates from 1944. These are cosmetic labels in `Eras`; adjust if you care.

## 5. How this was checked

These checks used one-off scripts written for the review; they aren't part of the repository.

- **Golden-output harness:** loads the plugin DLL against real Jellyfin 10.11.3 types with fake library, HTTP and config. It runs the processor, task, controller and calculator through 9 configurations × 2 passes over ~32 movies, plus API sweeps, in en-US and de-DE. It was run for every commit and diffed against the previous one; each commit message says what changed.
- **Config page test (Playwright):** loads the page the way jellyfin-web does, then exercises load, save, blank prefix, calculator success, missing input and failures, plus computed styles and a screenshot.
- **Build:** a fresh clone, then `dotnet publish -c Release` (the README steps) builds with no warnings.
- **Not tested:** a live Jellyfin server or real OMDb/TMDB calls. Install the built DLL on a test server and run the task once before relying on it.
