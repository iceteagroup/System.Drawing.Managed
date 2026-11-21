// Compares engine measurements (measure-browser.js / sdm output) with a reference engine and writes a markdown report.
// Usage: node compare.js <cases.json> <out.md> <reference.json> <other.json>... [--pairs a:b,c:d]
// Without --pairs every other engine is compared with the reference; with it, the named engine pairs (reference:other).
'use strict';
const fs = require('fs');

const args = process.argv.slice(2);
let pairsArg = null;
const files = [];
for (let i = 0; i < args.length; i++) {
  if (args[i] === '--pairs') {
    pairsArg = args[++i];
  } else {
    files.push(args[i]);
  }
}
const [casesPath, outPath, ...engineFiles] = files;
const { cases } = JSON.parse(fs.readFileSync(casesPath, 'utf8'));
const engines = engineFiles.map(f => JSON.parse(fs.readFileSync(f, 'utf8')));
const byName = Object.fromEntries(engines.map(e => [e.engine, Object.fromEntries(e.results.map(r => [r.id, r]))]));
const caseById = Object.fromEntries(cases.map(c => [c.id, c]));

// The width of the text: the box of an unconstrained block, else the widest line (both without hanging spaces).
function textWidth(c, r) {
  if (r.tw != null) {
    return r.tw;
  }
  if (c.width == null) {
    return r.w;
  }
  return r.lines.length ? Math.max(...r.lines.map(l => l.w)) : 0;
}

// Line breaks: the offset of the first non-white-space character of each line after the first.
function breaks(c, r) {
  const out = [];
  r.lines.forEach((l, k) => {
    if (k === 0) {
      return;
    }
    let s = l.s;
    while (s < l.e && /\s/.test(c.text[s])) {
      s++;
    }
    out.push(s);
  });
  return out.join(',');
}

function compare(refName, otherName) {
  const ref = byName[refName];
  const other = byName[otherName];
  const rows = [];
  for (const c of cases) {
    const a = ref[c.id];
    const b = other[c.id];
    if (!a || !b) {
      continue;
    }
    const dw = textWidth(c, b) - textWidth(c, a);
    const dh = b.h - a.h;
    const sameBreaks = breaks(c, a) === breaks(c, b) && a.lines.length === b.lines.length;
    rows.push({ c, a, b, dw, dh, sameBreaks });
  }
  return rows;
}

function stats(rows) {
  const n = rows.length || 1;
  const abs = v => Math.abs(v);
  const eps = 1 / 64 + 1e-6;
  return {
    n: rows.length,
    maxW: Math.max(0, ...rows.map(r => abs(r.dw))),
    meanW: rows.reduce((s, r) => s + abs(r.dw), 0) / n,
    maxH: Math.max(0, ...rows.map(r => abs(r.dh))),
    meanH: rows.reduce((s, r) => s + abs(r.dh), 0) / n,
    breaks: 100 * rows.filter(r => r.sameBreaks).length / n,
    within05: 100 * rows.filter(r => r.sameBreaks && abs(r.dw) <= 0.5 && abs(r.dh) <= 0.5).length / n,
    exactW: 100 * rows.filter(r => abs(r.dw) <= eps).length / n,
    exactH: 100 * rows.filter(r => abs(r.dh) <= eps).length / n,
  };
}

const f2 = v => v.toFixed(2);
const f1 = v => v.toFixed(1);
function statRow(label, s) {
  return `| ${label} | ${s.n} | ${f2(s.maxW)} | ${f2(s.meanW)} | ${f2(s.maxH)} | ${f2(s.meanH)} | ${f1(s.breaks)}% | ${f1(s.within05)}% | ${f1(s.exactW)}% | ${f1(s.exactH)}% |`;
}
const header = '| Comparison | Cases | Max dW | Mean dW | Max dH | Mean dH | Same breaks | Within 0.5 px | W exact (1/64) | H exact |\n|---|---|---|---|---|---|---|---|---|---|';

let pairs;
if (pairsArg) {
  pairs = pairsArg.split(',').map(p => p.split(':'));
} else {
  pairs = engines.slice(1).map(e => [engines[0].engine, e.engine]);
}

const lines = ['# Text layout comparison', ''];
for (const e of engines) {
  lines.push(`- **${e.engine}**${e.version ? ` ${e.version}` : ''}${e.userAgent ? ` (${e.userAgent})` : ''}`);
}
lines.push('', `${cases.length} cases. dW: text width difference (unconstrained block width, or widest line), dH: block height difference, in CSS px. "Within 0.5 px": same line breaks and both differences at most 0.5 px.`, '', '## Summary', '', header);
const summary = {};
const all = {};
for (const [a, b] of pairs) {
  if (!byName[a] || !byName[b]) {
    continue;
  }
  const rows = compare(a, b);
  all[`${a}:${b}`] = rows;
  const s = stats(rows);
  summary[`${b} vs ${a}`] = s;
  lines.push(statRow(`${b} vs ${a}`, s));
}

for (const [key, rows] of Object.entries(all)) {
  const [a, b] = key.split(':');
  lines.push('', `## ${b} vs ${a}`, '', '### By kind', '', header);
  const kinds = [...new Set(rows.map(r => r.c.kind))];
  for (const k of kinds) {
    lines.push(statRow(k, stats(rows.filter(r => r.c.kind === k))));
  }
  const families = [...new Set(rows.map(r => r.c.family))];
  lines.push('', '### By family', '', header);
  for (const f of families) {
    lines.push(statRow(f, stats(rows.filter(r => r.c.family === f))));
  }
  const worst = rows
    .map(r => ({ ...r, score: (r.sameBreaks ? 0 : 1000) + Math.max(Math.abs(r.dw), Math.abs(r.dh)) }))
    .filter(r => r.score > 1 / 64 + 1e-6)
    .sort((x, y) => y.score - x.score)
    .slice(0, 30);
  lines.push('', '### Worst cases', '', '| Case | Font | Size | Width | white-space / overflow-wrap / line-height | Text | Lines | dW | dH |', '|---|---|---|---|---|---|---|---|---|');
  for (const r of worst) {
    const c = r.c;
    const style = `${c.bold ? 'B' : ''}${c.italic ? 'I' : ''}`;
    const text = JSON.stringify(c.text.length > 40 ? c.text.slice(0, 40) + '...' : c.text).replace(/\|/g, '\\|');
    lines.push(`| ${c.id} | ${c.family} ${style} | ${c.size} | ${c.width ?? '-'} | ${c.whiteSpace} / ${c.overflowWrap} / ${c.lineHeight} | ${text} | ${r.a.lines.length} / ${r.b.lines.length}${r.sameBreaks ? '' : ' (breaks differ)'} | ${f2(r.dw)} | ${f2(r.dh)} |`);
  }
}

fs.writeFileSync(outPath, lines.join('\n') + '\n');
fs.writeFileSync(outPath.replace(/\.md$/, '') + '.summary.json', JSON.stringify(summary, null, 1));
console.log(lines.slice(0, lines.indexOf('') >= 0 ? 12 + pairs.length + engines.length : 20).join('\n'));
