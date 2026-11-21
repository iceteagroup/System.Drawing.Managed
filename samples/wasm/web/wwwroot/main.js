// Copyright (c) Ice Tea Group LLC.
// Runs the scenarios and shows each output with its times: this build, native .NET (native.txt) and the other
// WebAssembly build (other.txt), both written next to index.html by run.sh.
import { dotnet } from './_framework/dotnet.js'
const parse = t => Object.fromEntries(t.trim().split('\n').filter(l => l.includes('\t')).map(l => { const c = l.split('\t'); return [c[0], c]; }));
const fmt = v => (v === undefined || v === 'ERROR') ? '–' : (+v < 10 ? (+v).toFixed(1) : Math.round(+v)) + ' ms';
async function show(result, thumbsJson) {
  const mode = new URLSearchParams(location.search).get('mode') || 'build';
  const live = parse(result);
  const native = parse(await fetch('native.txt').then(r => r.ok ? r.text() : '').catch(() => ''));
  const other = parse(await fetch('other.txt').then(r => r.ok ? r.text() : '').catch(() => ''));
  const thumbs = Object.fromEntries(JSON.parse(thumbsJson).map(t => [t.name, t.png]));
  const names = Object.keys(live);
  const total = n => names.reduce((s, k) => s + (+(n[k]?.[1]) || 0), 0);
  document.getElementById('sum').innerHTML =
    `Total of the ${names.length} cases: <b>${fmt(total(native))}</b> native · <b>${fmt(total(live))}</b> in this browser (WebAssembly ${mode}) · ${fmt(total(other))} WebAssembly ${mode === 'AOT' ? 'interpreter' : 'AOT'}`;
  const grid = document.getElementById('grid');
  for (const n of names) {
    const c = live[n], nat = native[n]?.[1], o = other[n]?.[1];
    const ratio = nat && c[1] !== 'ERROR' ? (+c[1] / +nat).toFixed(1) + '× native' : '';
    const same = c[3] === '-' ? '' : native[n]?.[3] === c[3] ? '<span class="ok">pixels identical to native</span>' : (c[3] === '-' ? '' : '<span class="df">pixels differ from native</span>');
    const img = thumbs[n] ? `<img src="data:image/png;base64,${thumbs[n]}">` : `<div class="noimg">encoder: no image output</div>`;
    grid.insertAdjacentHTML('beforeend', `<div class="t"><div class="n">${n}</div>${img}
      <div class="m"><span class="big">${fmt(c[1])}</span> <span class="lbl">WebAssembly ${mode}</span> <span class="r">${ratio}</span></div>
      <div class="s">native .NET ${fmt(nat)} · WebAssembly ${mode === 'AOT' ? 'interpreter' : 'AOT'} ${fmt(o)}</div><div class="s">${same}</div></div>`);
  }
}
const { setModuleImports } = await dotnet.create();
setModuleImports('main.js', { setTitle: t => { document.title = t; }, show });
await dotnet.run();
