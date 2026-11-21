// Copyright (c) Ice Tea Group LLC.
// Opens the page in headless Chromium, waits for the scenarios, saves the console log and a full-page screenshot.
const { chromium } = require('playwright');
(async () => {
  const [url, out, shot] = process.argv.slice(2);
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 1232, height: 900 }, deviceScaleFactor: 2 });
  const lines = [];
  page.on('console', m => lines.push(m.text()));
  page.on('pageerror', e => lines.push('PAGEERROR ' + e.message));
  const t0 = Date.now();
  await page.goto(url);
  try { await page.waitForFunction(() => document.title === 'DONE', null, { timeout: 900000, polling: 1000 }); }
  catch (e) { lines.push('TIMEOUT ' + e.message); }
  lines.push(`WALL ${(Date.now() - t0) / 1000}s`);
  await page.waitForTimeout(1500);
  if (shot) await page.screenshot({ path: shot, fullPage: true });
  require('fs').writeFileSync(out, lines.join('\n'));
  await browser.close();
})();
