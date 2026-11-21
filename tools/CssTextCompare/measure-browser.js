// Measures cases.json in a browser through Playwright: the size of each text block, its lines (start/end offsets,
// width) and line tops. The fonts are served from ./fonts over a local HTTP server and loaded with @font-face.
// Usage: node measure-browser.js <chromium|firefox|webkit> <cases.json> <out.json> [label]
// Chromium on Linux without font hinting: BROWSER_ARGS=--font-render-hinting=none.
'use strict';
const fs = require('fs');
const http = require('http');
const path = require('path');
const os = require('os');
const playwright = require('playwright');

const [browserName = 'chromium', casesPath = 'cases.json', outPath = 'browser.json', label] = process.argv.slice(2);
// BROWSER_ARGS: extra browser command line arguments (e.g. --font-render-hinting=none for Chromium on Linux).
const launchArgs = (process.env.BROWSER_ARGS || '').split(' ').filter(a => a);
const { families, cases } = JSON.parse(fs.readFileSync(casesPath, 'utf8'));
const fontDir = path.join(__dirname, 'fonts');

function faceCss() {
  const rules = [];
  for (const fam of Object.values(families)) {
    for (const [style, key] of Object.entries(fam.faces)) {
      const weight = style.includes('b') ? 700 : 400;
      const italic = style.includes('i') ? 'italic' : 'normal';
      rules.push(`@font-face { font-family: "${fam.name}"; src: url("/fonts/${key}.ttf") format("truetype"); font-weight: ${weight}; font-style: ${italic}; }`);
    }
  }
  return rules.join('\n');
}

const page = `<!doctype html><html><head><meta charset="utf-8"><style>
${faceCss()}
html, body { margin: 0; padding: 0; }
#host { position: absolute; left: 0; top: 0; width: 100000px; }
#host > div { margin: 0; padding: 0; border: 0; letter-spacing: 0; word-spacing: 0; text-indent: 0; font-kerning: auto; }
</style></head><body><div id="host"></div></body></html>`;

const server = http.createServer((req, res) => {
  if (req.url.startsWith('/fonts/')) {
    const file = path.join(fontDir, path.basename(req.url));
    if (fs.existsSync(file)) {
      res.writeHead(200, { 'Content-Type': 'font/ttf', 'Access-Control-Allow-Origin': '*' });
      res.end(fs.readFileSync(file));
      return;
    }
    res.writeHead(404);
    res.end();
    return;
  }
  res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
  res.end(page);
});

function measureAll(input) {
  const { cases, families } = input;
  const host = document.getElementById('host');
  const results = [];
  const r64 = v => Math.round(v * 64) / 64;
  for (const c of cases) {
    const box = document.createElement('div');
    const s = box.style;
    s.fontFamily = `"${families[c.family].name}"`;
    s.fontSize = c.size + 'px';
    s.fontWeight = c.bold ? '700' : '400';
    s.fontStyle = c.italic ? 'italic' : 'normal';
    s.whiteSpace = c.whiteSpace;
    s.overflowWrap = c.overflowWrap;
    s.lineHeight = typeof c.lineHeight === 'number' ? String(c.lineHeight) : c.lineHeight;
    if (c.width == null) {
      s.display = 'inline-block';
    } else {
      s.width = c.width + 'px';
    }
    box.textContent = c.text;
    host.appendChild(box);
    const br = box.getBoundingClientRect();
    const node = box.firstChild;
    const range = document.createRange();
    const chars = [];
    for (let i = 0; node && i < c.text.length; i++) {
      const code = c.text.charCodeAt(i);
      const units = code >= 0xD800 && code <= 0xDBFF ? 2 : 1;
      range.setStart(node, i);
      range.setEnd(node, i + units);
      const rects = range.getClientRects();
      if (rects.length > 0) {
        const rc = rects[0];
        chars.push({ i, n: units, top: rc.top - br.top, left: rc.left - br.left, right: rc.right - br.left, h: rc.height, ws: /\s/.test(c.text[i]) });
      }
      i += units - 1;
    }
    // Lines: consecutive characters with the same top.
    const lines = [];
    let cur = null;
    for (const ch of chars) {
      if (cur && Math.abs(ch.top - cur.top) < 1) {
        cur.chars.push(ch);
      } else {
        cur = { top: ch.top, chars: [ch] };
        lines.push(cur);
      }
    }
    const outLines = lines.map(l => {
      const ink = l.chars.filter(ch => !ch.ws && ch.right > ch.left);
      const left = Math.min(...l.chars.map(ch => ch.left));
      const right = ink.length ? Math.max(...ink.map(ch => ch.right)) : left;
      const rightAll = Math.max(...l.chars.map(ch => ch.right));
      const last = l.chars[l.chars.length - 1];
      return { s: l.chars[0].i, e: last.i + last.n, x: r64(left), w: r64(right - left), wa: r64(rightAll - left), t: r64(l.top) };
    });
    results.push({ id: c.id, w: r64(br.width), h: r64(br.height), lines: outLines });
    host.removeChild(box);
  }
  return results;
}

(async () => {
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const port = server.address().port;
  const browserType = playwright[browserName];
  const browser = await browserType.launch({ args: launchArgs });
  const context = await browser.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
  const p = await context.newPage();
  await p.goto(`http://127.0.0.1:${port}/`);
  const loaded = await p.evaluate(async fams => {
    const out = [];
    for (const fam of Object.values(fams)) {
      for (const style of Object.keys(fam.faces)) {
        const spec = `${style.includes('i') ? 'italic ' : ''}${style.includes('b') ? '700 ' : '400 '}16px "${fam.name}"`;
        const faces = await document.fonts.load(spec);
        out.push(`${spec}: ${faces.length}`);
      }
    }
    await document.fonts.ready;
    return out;
  }, families);
  const missing = loaded.filter(l => l.endsWith(': 0'));
  if (missing.length) {
    throw new Error('Fonts not loaded: ' + missing.join(', '));
  }
  const ua = await p.evaluate(() => navigator.userAgent);
  const results = [];
  const batch = 200;
  for (let i = 0; i < cases.length; i += batch) {
    results.push(...await p.evaluate(measureAll, { cases: cases.slice(i, i + batch), families }));
  }
  const engine = label || `${browserName}-${os.platform() === 'win32' ? 'windows' : os.platform()}`;
  fs.writeFileSync(outPath, JSON.stringify({ engine, userAgent: ua, version: browser.version(), results }));
  console.log(`${engine} (${browser.version()}): ${results.length} cases -> ${outPath}`);
  await browser.close();
  server.close();
})().catch(e => {
  console.error(e);
  process.exit(1);
});
