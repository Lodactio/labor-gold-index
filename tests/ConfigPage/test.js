// Usage: node test.js <configPage.html> <out.json> <screenshot.png>
// Loads the page the way jellyfin-web does (extract div[data-role=page], re-create <script>s),
// stubs Dashboard/ApiClient, and records every observable interaction.
const fs = require('fs');
const { chromium } = require('playwright');
const [,, htmlPath, outPath, shotPath] = process.argv;
const html = fs.readFileSync(htmlPath, 'utf8');

(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 900, height: 600 }, deviceScaleFactor: 1 });
  const results = {};
  await page.setContent('<!DOCTYPE html><html><head><meta charset="utf-8"></head><body><div id="viewContainer"></div></body></html>');
  await page.evaluate((html) => {
    window.__log = [];
    const log = (...a) => window.__log.push(a.map(x => typeof x === 'string' ? x : JSON.stringify(x)).join(' '));
    window.__serverConfig = { OmdbApiKey: 'o-key', TmdbApiKey: 't-key', BaseYear: 1971, UseCriticRatingField: true,
      AddLaborGoldTags: false, TagPrefix: 'XY', AppendToOverview: true, CurrencyLabel: '1920 Gold-$' };
    window.__fetchMode = 'ok';
    window.Dashboard = {
      showLoadingMsg: () => log('showLoadingMsg'),
      hideLoadingMsg: () => log('hideLoadingMsg'),
      processPluginConfigurationUpdateResult: (r) => log('processPluginConfigurationUpdateResult', r === undefined ? 'undefined' : r),
    };
    window.ApiClient = {
      getPluginConfiguration: (id) => { log('getPluginConfiguration', id); return Promise.resolve(JSON.parse(JSON.stringify(window.__serverConfig))); },
      updatePluginConfiguration: (id, cfg) => { log('updatePluginConfiguration', id, cfg); return Promise.resolve({ ok: true }); },
      getUrl: (path, params) => path + '?' + new URLSearchParams(params).toString(),
      fetch: (req) => {
        log('fetch', req);
        if (window.__fetchMode === 'fail') return Promise.reject({ status: 400 });
        if (window.__fetchMode === 'failjson') return Promise.reject({ status: 400,
          json: () => Promise.resolve({ Error: 'No data available for year 1850' }) });
        return Promise.resolve({ NominalValue: 2800000000, Year: 2019, BaseYear: 1971, GoldOzBuyableInYear: 49.33433864713485,
          GoldOzBuyableInBaseYear: 253.3234859675037, LaborGoldRatio: 0.19474926, AdjustedValue: 545297928.3 });
      },
    };
    // jellyfin-web parseHtml(): keep only div[data-role="page"], then re-create scripts so they execute
    const wrapper = document.createElement('div');
    wrapper.innerHTML = html.replaceAll('<!--<script', '<script').replaceAll('</script>-->', '</script>');
    const view = wrapper.querySelector('div[data-role="page"]');
    document.getElementById('viewContainer').appendChild(view);
    for (const old of view.querySelectorAll('script')) {
      const s = document.createElement('script');
      for (const a of old.attributes) s.setAttribute(a.name, a.value);
      s.textContent = old.textContent;
      old.replaceWith(s);
    }
    view.dispatchEvent(new Event('pageshow'));
  }, html);
  await page.waitForTimeout(200);
  const fields = () => page.evaluate(() => Object.fromEntries(
    [...document.querySelectorAll('#LaborGoldConfigPage input, #LaborGoldConfigPage select')]
      .map(e => [e.id, e.type === 'checkbox' ? e.checked : e.value])));
  results.afterLoad = await fields();

  // Load with an empty/odd server config to exercise the fallbacks
  await page.evaluate(() => { window.__serverConfig = { BaseYear: 0, TagPrefix: '', AddLaborGoldTags: true }; window.__log = [];
    document.querySelector('#LaborGoldConfigPage').dispatchEvent(new Event('pageshow')); });
  await page.waitForTimeout(100);
  results.afterLoadEmpty = await fields();

  // Edit + save
  await page.evaluate(() => { window.__log = []; window.__serverConfig = { BaseYear: 1920, TagPrefix: 'LG', CurrencyLabel: 'keep-me' }; });
  await page.fill('#txtOmdbApiKey', 'new-o');
  await page.fill('#txtTmdbApiKey', 'new-t');
  await page.selectOption('#selBaseYear', '2000');
  await page.uncheck('#chkUseCriticRating');
  await page.check('#chkAddTags');
  await page.fill('#txtTagPrefix', 'ZZ');
  await page.evaluate(() => document.querySelector('#LaborGoldConfigForm').requestSubmit());
  await page.waitForTimeout(100);
  results.saveLog = await page.evaluate(() => window.__log);

  // Save with a blank prefix
  await page.evaluate(() => { window.__log = []; });
  await page.fill('#txtTagPrefix', '');
  await page.evaluate(() => document.querySelector('#LaborGoldConfigForm').requestSubmit());
  await page.waitForTimeout(100);
  results.saveBlankPrefixLog = await page.evaluate(() => window.__log);

  // Calculator: success
  await page.evaluate(() => { window.__log = []; });
  await page.fill('#calcAmount', '2800000000');
  await page.fill('#calcYear', '2019');
  await page.click('#btnCalculate');
  await page.waitForTimeout(100);
  results.calcOk = await page.evaluate(() => ({ log: window.__log, display: document.querySelector('#calcResult').style.display,
    html: document.querySelector('#calcResult').innerHTML }));

  // Calculator: missing input, then server error
  await page.evaluate(() => { window.__log = []; });
  await page.fill('#calcYear', '');
  await page.click('#btnCalculate');
  await page.waitForTimeout(50);
  results.calcMissingInputLog = await page.evaluate(() => window.__log);
  await page.evaluate(() => { window.__log = []; window.__fetchMode = 'fail'; document.querySelector('#calcResult').style.display = 'none'; });
  await page.fill('#calcYear', '1850');
  await page.click('#btnCalculate');
  await page.waitForTimeout(100);
  results.calcFail = await page.evaluate(() => ({ log: window.__log, display: document.querySelector('#calcResult').style.display,
    html: document.querySelector('#calcResult').innerHTML }));

  // Server error with a JSON body, shown over a previous result
  await page.evaluate(() => { window.__log = []; window.__fetchMode = 'ok'; });
  await page.fill('#calcYear', '2019');
  await page.click('#btnCalculate');
  await page.waitForTimeout(100);
  await page.evaluate(() => { window.__log = []; window.__fetchMode = 'failjson'; });
  await page.fill('#calcYear', '1850');
  await page.click('#btnCalculate');
  await page.waitForTimeout(100);
  results.calcFailJson = await page.evaluate(() => ({ log: window.__log, display: document.querySelector('#calcResult').style.display,
    html: document.querySelector('#calcResult').innerHTML }));

  // Screenshot with a known state for visual comparison
  await page.evaluate(() => { window.__fetchMode = 'ok'; });
  await page.fill('#calcYear', '2019');
  await page.click('#btnCalculate');
  await page.waitForTimeout(100);
  await page.screenshot({ path: shotPath, fullPage: true });
  results.computedStyles = await page.evaluate(() => {
    const pick = (sel) => [...document.querySelectorAll(sel)].map(e => { const c = getComputedStyle(e);
      return [c.display, c.gap, c.flexWrap, c.flex, c.minWidth, c.marginTop, c.padding, c.background, c.borderRadius, c.border, c.width, c.borderCollapse, c.textAlign, c.borderBottom].join('|'); });
    return { row: pick('#calcAmount, #calcYear').map((_, i) => i), containers: [document.querySelector('#calcAmount').closest('.inputContainer').parentElement].concat([...document.querySelectorAll('#calcAmount, #calcYear')].map(e => e.closest('.inputContainer')), [...document.querySelectorAll('#calcResult, .tblLGTiers, .tblLGTiers tr, .tblLGTiers th, .tblLGTiers td')]).map(e => { const c = getComputedStyle(e); return [e.tagName, c.display, c.gap, c.flexWrap, c.flex, c.minWidth, c.marginTop, c.padding, c.background, c.borderRadius, c.border, c.width, c.borderCollapse, c.textAlign, c.borderBottom].join('|'); }) };
  });
  results.pageErrors = [];
  fs.writeFileSync(outPath, JSON.stringify(results, null, 2));
  await browser.close();
  console.log('wrote', outPath);
})().catch(e => { console.error(e); process.exit(1); });
