// Measures the text feature cases (features/cases.json) in a browser through Playwright: each case is a text block
// with a CSS style object (letter-spacing, word-spacing, word-break, hyphens, text-align, font-feature-settings,
// font-variation-settings...). Records the block size, its lines (start offset, left, ink width, top) and the left and
// right of each character (justification places characters, not only lines).
// Usage: BROWSER_ARGS=--font-render-hinting=none node measure-features.js <cases.json> <out.json>
'use strict';
const fs = require('fs');
const http = require('http');
const path = require('path');
const playwright = require('playwright');

const [casesPath = 'features/cases.json', outPath = 'golden/features-chromium-linux.json'] = process.argv.slice(2);
const launchArgs = (process.env.BROWSER_ARGS || '').split(' ').filter(a => a);
const input = JSON.parse(fs.readFileSync(casesPath, 'utf8'));
const dirs = [path.join(__dirname, 'fonts'), path.join(__dirname, 'features', 'fonts')];

const rules = Object.values(input.families).map(f =>
  `@font-face { font-family: "${f.name}"; src: url("/fonts/${f.file}") format("truetype"); }`);
const page = `<!doctype html><html><head><meta charset="utf-8"><style>
${rules.join('\n')}
${input.css || ''}
html, body { margin: 0; padding: 0; }
#host { position: absolute; left: 0; top: 0; width: 100000px; }
#host > div { margin: 0; padding: 0; border: 0; text-indent: 0; font-kerning: auto; white-space: normal; }
</style></head><body><div id="host"></div></body></html>`;

const server = http.createServer((req, res) => {
  if (req.url.startsWith('/fonts/')) {
    for (const dir of dirs) {
      const file = path.join(dir, path.basename(req.url));
      if (fs.existsSync(file)) {
        res.writeHead(200, { 'Content-Type': 'font/ttf' });
        res.end(fs.readFileSync(file));
        return;
      }
    }

    res.writeHead(404);
    res.end();
    return;
  }

  res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
  res.end(page);
});

function measureAll(input) {
  const host = document.getElementById('host');
  const r64 = v => Math.round(v * 64) / 64;
  return input.cases.map(c => {
    const box = document.createElement('div');
    const s = box.style;
    s.fontFamily = `"${input.families[c.family].name}"`;
    s.fontSize = c.size + 'px';
    s.lineHeight = 'normal';
    if (c.width == null) {
      s.display = 'inline-block';
      s.whiteSpace = 'pre';
    } else {
      s.width = c.width + 'px';
    }

    for (const [k, v] of Object.entries(c.style || {})) {
      s.setProperty(k, v);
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
        chars.push({ i, n: units, top: rc.top - br.top, left: rc.left - br.left, right: rc.right - br.left, ws: /\s/.test(c.text[i]) });
      }

      i += units - 1;
    }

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

    host.removeChild(box);
    return {
      id: c.id,
      w: r64(br.width),
      h: r64(br.height),
      lines: lines.map(l => {
        const ink = l.chars.filter(ch => !ch.ws && ch.right > ch.left);
        const left = Math.min(...l.chars.map(ch => ch.left));
        const right = ink.length ? Math.max(...ink.map(ch => ch.right)) : left;
        return [l.chars[0].i, r64(left), r64(right - left), r64(l.top)];
      }),
      chars: chars.map(ch => [ch.i, r64(ch.left), r64(ch.right)]),
    };
  });
}

(async () => {
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  const port = server.address().port;
  const browser = await playwright.chromium.launch({ args: launchArgs });
  const context = await browser.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
  const p = await context.newPage();
  await p.goto(`http://127.0.0.1:${port}/`);
  await p.evaluate(async fams => {
    for (const f of Object.values(fams)) {
      await document.fonts.load(`16px "${f.name}"`);
    }

    await document.fonts.ready;
  }, input.families);
  const results = await p.evaluate(measureAll, input);
  fs.writeFileSync(outPath, JSON.stringify({ engine: 'chromium-linux', version: browser.version(), results }, null, 0));
  console.log(`chromium ${browser.version()}: ${results.length} cases -> ${outPath}`);
  await browser.close();
  server.close();
})().catch(e => {
  console.error(e);
  process.exit(1);
});
