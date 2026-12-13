# Tests

Two tools used to check changes during the [December 2026 review](../docs/code-review-2026-12.md). Neither is part of the plugin build.

## Golden-output harness (`Harness/`)

Runs the real plugin code (processor, scheduled task, API controller, calculator) against Jellyfin 10.11.3 types, with a fake library, fake OMDb/TMDB responses and fake plugin paths. It runs 9 configurations × 2 passes over about 32 movies plus API sweeps and writes every observable output (tags, Critic Rating, overview, API responses, logs) to a text file.

It has no expected output. To check a change, run it before and after, then diff:

```bash
dotnet run -c Release --project tests/Harness -- en-US /tmp/before.txt
# ...make the change...
dotnet run -c Release --project tests/Harness -- en-US /tmp/after.txt
diff /tmp/before.txt /tmp/after.txt
```

Arguments: culture (`en-US`, `de-DE`, …), output file, and optionally `notask` to skip the scheduled-task run. Run a second culture such as `de-DE` to catch locale-dependent formatting.

## Config page test (`ConfigPage/test.js`)

Loads `Configuration/configPage.html` the way jellyfin-web does (keeps only the page `div`, re-creates its scripts), with `Dashboard` and `ApiClient` stubbed. It exercises load, save, a blank tag prefix, and calculator success, missing input and failures. It records computed styles and takes a screenshot.

Needs Node.js and Playwright with Chromium (`npm install playwright && npx playwright install chromium`):

```bash
node tests/ConfigPage/test.js Configuration/configPage.html /tmp/page.json /tmp/page.png
```

As with the harness, compare the JSON (and screenshot) from before and after a change.
