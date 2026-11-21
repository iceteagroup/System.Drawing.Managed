// Writes a compact golden file from a browser result (measure-browser.js) for the SDM unit tests:
// {engine, version, results: [[id, textWidth, height, [[start, end, width], ...]], ...]}.
// textWidth is the block width of an unconstrained case and the widest line of a constrained one.
// Usage: node make-golden.js <cases.json> <browser.json> <out.json>
'use strict';
const fs = require('fs');
const [casesPath, inPath, outPath] = process.argv.slice(2);
const cases = Object.fromEntries(JSON.parse(fs.readFileSync(casesPath, 'utf8')).cases.map(c => [c.id, c]));
const data = JSON.parse(fs.readFileSync(inPath, 'utf8'));
const results = data.results.map(r => {
  const c = cases[r.id];
  const tw = c.width == null ? r.w : (r.lines.length ? Math.max(...r.lines.map(l => l.w)) : 0);
  return [r.id, tw, r.h, r.lines.map(l => [l.s, l.e, l.w])];
});
fs.writeFileSync(outPath, JSON.stringify({ engine: data.engine, version: data.version, userAgent: data.userAgent, results }));
console.log(`${results.length} results -> ${outPath}`);
