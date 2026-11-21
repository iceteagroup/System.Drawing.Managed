// Probes the text layout rules of a browser in detail (complements measure-browser.js):
//   metrics:  per family, style and size: the height of a one-line block with line-height: normal, the baseline
//             offset from its top and the height of a character box (the content area);
//   advances: per family, style and size: the width of each character of the cases, once and repeated 60 times
//             (also for regular-only copies of Cmp Mono and Cmp Sans: synthetic bold of a monospaced font);
//   breaks:   the break opportunities of strings (the lines of a block of width 0, white-space: normal);
//   fit:      the number of lines of a two-word text in widths around its max-content width (steps of 1/240 px).
// Raw floats (no rounding). Usage: node probe-browser.js <chromium|firefox> <cases.json> <out.json> [label]
'use strict';
const fs = require('fs');
const http = require('http');
const path = require('path');
const os = require('os');
const playwright = require('playwright');

const [browserName = 'firefox', casesPath = 'cases.json', outPath = 'probe.json', label] = process.argv.slice(2);
// BROWSER_ARGS: extra browser command line arguments (e.g. --font-render-hinting=none for Chromium on Linux).
const launchArgs = (process.env.BROWSER_ARGS || '').split(' ').filter(a => a);
const { families: caseFamilies, cases } = JSON.parse(fs.readFileSync(casesPath, 'utf8'));
// The case families plus regular-only copies of a monospaced and a proportional font (synthetic bold of each).
const families = {
  ...caseFamilies,
  monosyn: { name: 'Cmp Mono Synthetic', faces: { r: 'mono-r' } },
  sanssyn: { name: 'Cmp Sans Synthetic', faces: { r: 'sans-r' } },
};
const fontDir = path.join(__dirname, 'fonts');

let css = '';
for (const f of Object.values(families)) {
  for (const [st, k] of Object.entries(f.faces)) {
    css += `@font-face{font-family:"${f.name}";src:url(/fonts/${k}.ttf) format("truetype");font-weight:${st.includes('b') ? 700 : 400};font-style:${st.includes('i') ? 'italic' : 'normal'}}\n`;
  }
}
const page = `<!doctype html><html><head><meta charset="utf-8"><style>${css}
html,body{margin:0;padding:0} #host{position:absolute;left:0;top:0;width:100000px}
#host div{margin:0;padding:0;border:0;letter-spacing:0;word-spacing:0;text-indent:0;font-kerning:auto}
</style></head><body><div id="host"></div></body></html>`;
const server = http.createServer((q, r) => {
  if (q.url.startsWith('/fonts/')) {
    const file = path.join(fontDir, path.basename(q.url));
    if (fs.existsSync(file)) {
      r.writeHead(200, { 'Content-Type': 'font/ttf' });
      r.end(fs.readFileSync(file));
      return;
    }
    r.writeHead(404);
    r.end();
    return;
  }
  r.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
  r.end(page);
});

const STYLES = [['r', false, false], ['b', true, false], ['i', false, true], ['bi', true, true]];
const METRIC_SIZES = [];
for (let s = 6; s <= 72; s++) {
  METRIC_SIZES.push(s);
}
METRIC_SIZES.push(9.5, 10.5, 10.667, 11.5, 12.5, 13.333, 14.5, 14.667, 15.5, 17.3, 18.667, 21.333, 26.667);
const ADVANCE_SIZES = [9, 10, 11, 12, 13, 13.333, 14, 15, 16, 18, 20, 24, 32, 48, 10.1, 15.7, 17.3];
const chars = [...new Set(cases.flatMap(c => [...c.text]))].filter(ch => !/[\n\r\t]/.test(ch));
const BREAK_STRINGS = [
  'https://example.com/a/very/long/path/without/any/spaces/index.html',
  'https://example.com/path?query=1&b=2',
  'http://www.example.org/foo-bar/baz_qux/a.b.c/1/2/3?x=y#frag',
  'user@example.com', 'first.last+tag@sub.example.co.uk', '@user', '#hashtag',
  'C:\\Path\\File.txt', '/usr/local/bin/node', './relative/path/file.js', 'a/b', 'a/1', '1/2', 'and/or', 'http://a/b',
  'slash/separated/paths', 'e-mail', 'hyphen-ated words', 'well-known-word', 'a-b', '1-2', 'x-1', '-leading', 'trailing-',
  'en\u2013dash', 'em\u2014dash', 'a\u2014b', 'ellipsis\u2026more', '(555) 010-9999', '$1,234.56', '3.14159', '50% off',
  'a+b=c', '"quoted"', '\u201Csmart\u201D quotes', 'it\u2019s', '(parentheses) and', 'x\u00B2 y', '\u20AC 9,99',
  'Total: $1,234.56 (incl. 19% VAT)', 'P. T, F. VA', '.,;:!?', 'a.b', 'a,b', 'a;b', 'a:b', 'a!b', 'a?b', 'a_b', 'a~b',
  'a=b', 'a&b', 'a|b', 'a*b', 'a%b', 'a(b)c', 'a[b]c', 'a{b}c', 'a<b>c', '10:30', '2024-01-02', 'v1.2.3', 'foo.bar.baz',
  'www.example.com', 'example.com/path', 'a/b/c/d', 'A/B', 'word/Word', 'x/', '/x', 'a//b', 'path/to/file-name_v2.txt',
  '\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3092\u6E2C\u5B9A\u3057\u307E\u3059\u3002',
  '\u4E2D\u6587\u6587\u672C\u6D4B\u91CF\uFF0C\u5305\u62EC\u6807\u70B9\u7B26\u53F7\uFF01\u6771\u4EAC\u90FD\u6E0B\u8C37\u533A\uFF08\u65E5\u672C\uFF09',
];
for (const c of cases) {
  if (c.kind === 'wrap' || c.kind === 'longword') {
    BREAK_STRINGS.push(c.text);
  }
}
const breakStrings = [...new Set(BREAK_STRINGS)];

function probeMetrics(input) {
  const { families, styles, sizes } = input;
  const host = document.getElementById('host');
  const items = [];
  for (const [key, fam] of Object.entries(families)) {
    for (const [st, bold, italic] of styles) {
      if (key === 'cjk' && st !== 'r') {
        continue;
      }
      for (const size of sizes) {
        const d = document.createElement('div');
        d.style.cssText = `display:inline-block;white-space:pre;line-height:normal;font-family:"${fam.name}";font-size:${size}px;font-weight:${bold ? 700 : 400};font-style:${italic ? 'italic' : 'normal'}`;
        d.appendChild(document.createTextNode('xH'));
        const mark = document.createElement('span');
        mark.style.cssText = 'display:inline-block;width:0;height:0;vertical-align:baseline';
        d.appendChild(mark);
        host.appendChild(d);
        items.push({ family: key, style: st, size, d, mark });
      }
    }
  }
  const out = items.map(it => {
    const br = it.d.getBoundingClientRect();
    const range = document.createRange();
    range.setStart(it.d.firstChild, 0);
    range.setEnd(it.d.firstChild, 1);
    const cr = range.getClientRects()[0];
    return {
      family: it.family, style: it.style, size: it.size,
      h: br.height, base: it.mark.getBoundingClientRect().top - br.top, ct: cr.top - br.top, ch: cr.height,
    };
  });
  host.textContent = '';
  return out;
}

function probeAdvances(input) {
  const { families, family, styles, sizes, chars } = input;
  const host = document.getElementById('host');
  const fam = families[family];
  const items = [];
  for (const [st, bold, italic] of styles) {
    if (family === 'cjk' && st !== 'r') {
      continue;
    }
    for (const size of sizes) {
      for (const ch of chars) {
        for (const n of [1, 60]) {
          const d = document.createElement('div');
          d.style.cssText = `display:inline-block;white-space:pre;font-family:"${fam.name}";font-size:${size}px;font-weight:${bold ? 700 : 400};font-style:${italic ? 'italic' : 'normal'}`;
          d.textContent = ch.repeat(n);
          host.appendChild(d);
          items.push({ st, size, ch, n, d });
        }
      }
    }
  }
  const out = {};
  for (const it of items) {
    const k = `${it.st}|${it.size}|${it.ch}`;
    out[k] = out[k] || [0, 0];
    out[k][it.n === 1 ? 0 : 1] = it.d.getBoundingClientRect().width;
  }
  host.textContent = '';
  return out;
}

function probeBreaks(input) {
  const { families, strings } = input;
  const host = document.getElementById('host');
  const out = [];
  for (const family of ['sans', 'mono']) {
    for (const text of strings) {
      const d = document.createElement('div');
      d.style.cssText = `width:0;white-space:normal;overflow-wrap:normal;font-family:"${families[family].name}";font-size:16px`;
      d.textContent = text;
      host.appendChild(d);
      const node = d.firstChild;
      const range = document.createRange();
      const starts = [];
      let top = null;
      for (let i = 0; i < text.length; i++) {
        range.setStart(node, i);
        range.setEnd(node, i + 1);
        const rc = range.getClientRects()[0];
        if (!rc) {
          continue;
        }
        if (top === null || Math.abs(rc.top - top) >= 1) {
          if (top !== null) {
            starts.push(i);
          }
          top = rc.top;
        }
      }
      out.push({ family, text, starts });
      host.removeChild(d);
    }
  }
  return out;
}

function probeFit(input) {
  const { families } = input;
  const host = document.getElementById('host');
  const out = [];
  const texts = ['Hello world', 'office affluent', 'AVA WAVE', 'iiii mmmm'];
  for (const family of ['sans', 'serif', 'liberation']) {
    for (const size of [13.333, 16, 17.3]) {
      for (const text of texts) {
        const d = document.createElement('div');
        d.style.cssText = `display:inline-block;white-space:normal;font-family:"${families[family].name}";font-size:${size}px`;
        d.textContent = text;
        host.appendChild(d);
        const w = d.getBoundingClientRect().width;
        const h1 = d.getBoundingClientRect().height;
        d.style.display = 'block';
        const steps = [];
        for (let k = -6; k <= 6; k++) {
          const width = Math.floor(w * 240) / 240 + k / 240;
          d.style.width = width + 'px';
          steps.push([width, d.getBoundingClientRect().height > h1 * 1.5 ? 2 : 1]);
        }
        out.push({ family, size, text, w, steps });
        host.removeChild(d);
      }
    }
  }
  return out;
}

(async () => {
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  const browser = await playwright[browserName].launch({ args: launchArgs });
  const p = await (await browser.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 })).newPage();
  await p.goto(`http://127.0.0.1:${server.address().port}/`);
  await p.evaluate(async fams => {
    for (const f of Object.values(fams)) {
      for (const st of Object.keys(f.faces)) {
        await document.fonts.load(`${st.includes('i') ? 'italic ' : ''}${st.includes('b') ? 700 : 400} 16px "${f.name}"`);
      }
    }
    await document.fonts.ready;
  }, families);
  const metrics = await p.evaluate(probeMetrics, { families, styles: STYLES, sizes: METRIC_SIZES });
  const advances = {};
  for (const family of Object.keys(families)) {
    advances[family] = await p.evaluate(probeAdvances, { families, family, styles: STYLES, sizes: ADVANCE_SIZES, chars: family === 'cjk' ? chars : chars.filter(ch => ch.charCodeAt(0) < 0x2E80) });
  }
  const breaks = await p.evaluate(probeBreaks, { families, strings: breakStrings });
  const fit = await p.evaluate(probeFit, { families });
  const ua = await p.evaluate(() => navigator.userAgent);
  const engine = label || `${browserName}-${os.platform() === 'win32' ? 'windows' : os.platform()}`;
  fs.writeFileSync(outPath, JSON.stringify({ engine, userAgent: ua, version: browser.version(), metrics, advances, breaks, fit }));
  console.log(`${engine} (${browser.version()}): ${metrics.length} metrics, ${breaks.length} break strings -> ${outPath}`);
  await browser.close();
  server.close();
})().catch(e => {
  console.error(e);
  process.exit(1);
});
