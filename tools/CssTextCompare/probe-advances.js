// Measures glyph advances precisely: the width of 10000 repetitions of a character at fractional font sizes.
// Usage: node probe-advances.js <chromium|firefox> <out.json>
'use strict';
const fs = require('fs');
const http = require('http');
const path = require('path');
const playwright = require('playwright');
const [browserName = 'chromium', outPath = 'advances.json'] = process.argv.slice(2);
const { families } = JSON.parse(fs.readFileSync(path.join(__dirname, 'cases.json'), 'utf8'));
let css = '';
for (const f of Object.values(families)) {
  for (const [st, k] of Object.entries(f.faces)) {
    css += `@font-face{font-family:"${f.name}";src:url(/fonts/${k}.ttf);font-weight:${st.includes('b') ? 700 : 400};font-style:${st.includes('i') ? 'italic' : 'normal'}}\n`;
  }
}
const page = `<!doctype html><meta charset="utf-8"><style>${css} body{margin:0} div{display:inline-block;white-space:pre}</style><body></body>`;
const server = http.createServer((q, r) => {
  if (q.url.startsWith('/fonts/')) {
    r.writeHead(200, { 'Content-Type': 'font/ttf' });
    r.end(fs.readFileSync(path.join(__dirname, 'fonts', path.basename(q.url))));
    return;
  }
  r.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
  r.end(page);
});
const probes = [];
for (const family of ['sans', 'mono', 'liberation', 'serif']) {
  for (const size of [9.5, 10.1, 11.5, 13.3, 13.333, 14.667, 15.7, 17.3, 21.9]) {
    for (const ch of ['n', 'i', 'W']) {
      probes.push({ family, size, ch });
    }
  }
}
(async () => {
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  const browser = await playwright[browserName].launch();
  const p = await browser.newPage();
  await p.goto(`http://127.0.0.1:${server.address().port}/`);
  await p.evaluate(async fams => {
    for (const f of Object.values(fams)) {
      for (const st of Object.keys(f.faces)) {
        await document.fonts.load(`${st.includes('i') ? 'italic ' : ''}${st.includes('b') ? 700 : 400} 16px "${f.name}"`);
      }
    }
  }, families);
  const out = await p.evaluate(({ probes, families }) => probes.map(pr => {
    const d = document.createElement('div');
    d.style.fontFamily = `"${families[pr.family].name}"`;
    d.style.fontSize = pr.size + 'px';
    d.textContent = pr.ch.repeat(10000);
    document.body.appendChild(d);
    const w = d.getBoundingClientRect().width;
    d.textContent = pr.ch;
    const w1 = d.getBoundingClientRect().width;
    d.remove();
    return { ...pr, w10000: w, w1 };
  }), { probes, families });
  fs.writeFileSync(outPath, JSON.stringify(out));
  console.log(`${out.length} probes -> ${outPath}`);
  await browser.close();
  server.close();
})().catch(e => { console.error(e); process.exit(1); });
