// Copyright (c) Ice Tea Group LLC.
//
// Renders every SVG in a folder with headless Chromium (Playwright) and with System.Drawing.Svg (tools/SvgRender),
// scores ours against Chrome with the same metric as the W3C conformance runner, and writes an HTML report.
//
// usage: node samples/compare.js [svgDir] [outDir] [--threshold N] [--iterations N]
//        defaults: samples/svg  samples/output  --iterations 9 (0 skips the timing)
//
// Timing is measured in-process on both sides, after warm-up, as the median of N runs:
//  - ours:   `SvgRender bench` (SvgDocument.Load from memory, then Render onto a cleared 32bpp Bitmap);
//  - Chrome: the SVG as an <img> from a fresh blob URL (decode = parse), then drawImage onto a CPU canvas
//            (willReadFrequently) and a 1-pixel getImageData, which forces the full software rasterization.
// The first render in our process (JIT compilation included) is reported separately as "first".
//
// Needs: Node with the `playwright` package and its Chromium (npm i playwright && npx playwright install chromium,
// or a pre-installed one), and the .NET 8 SDK. SvgRender is built (Release) on first use.

'use strict';
const fs = require('fs');
const path = require('path');
const { execFileSync } = require('child_process');

const repo = path.resolve(__dirname, '..');
const positional = process.argv.slice(2).filter((a, i, all) => !a.startsWith('--') && !(all[i - 1] || '').startsWith('--'));
const svgDir = path.resolve(positional[0] || path.join(__dirname, 'svg'));
const outDir = path.resolve(positional[1] || path.join(__dirname, 'output'));
const tIdx = process.argv.indexOf('--threshold');
const threshold = tIdx > 0 ? process.argv[tIdx + 1] : null;
const iIdx = process.argv.indexOf('--iterations');
const iterations = iIdx > 0 ? Math.max(0, parseInt(process.argv[iIdx + 1], 10) || 0) : 9;

/** Times Chrome in the page: decode (parse) and rasterization onto a CPU canvas; medians of n warm runs. */
async function chromeBench(page, svg, width, height, n) {
	return page.evaluate(async ({ svg, width, height, n }) => {
		const run = async i => {
			// A unique comment defeats any decoded-image cache between runs.
			const url = URL.createObjectURL(new Blob([svg + `<!-- run ${i} ${Math.random()} -->`], { type: 'image/svg+xml' }));
			const canvas = document.createElement('canvas');
			canvas.width = width;
			canvas.height = height;
			const ctx = canvas.getContext('2d', { willReadFrequently: true });
			const t0 = performance.now();
			const img = new Image();
			img.src = url;
			await img.decode();
			const t1 = performance.now();
			ctx.fillStyle = '#fff';
			ctx.fillRect(0, 0, width, height);
			ctx.drawImage(img, 0, 0, width, height);
			ctx.getImageData(0, 0, 1, 1);
			const t2 = performance.now();
			URL.revokeObjectURL(url);
			return [t1 - t0, t2 - t1];
		};
		const first = await run(-1);
		await run(-2);
		await run(-3);
		const runs = [];
		for (let i = 0; i < n; i++) runs.push(await run(i));
		const median = a => { a = a.slice().sort((x, y) => x - y); return a.length % 2 ? a[a.length >> 1] : (a[a.length / 2 - 1] + a[a.length / 2]) / 2; };
		return { firstRenderMs: first[1], loadMs: median(runs.map(r => r[0])), renderMs: median(runs.map(r => r[1])) };
	}, { svg, width, height, n });
}

function svgRenderDll() {
	// Always build (incremental, seconds when nothing changed): a stale SvgRender would time an old library.
	const dll = path.join(repo, 'tools/SvgRender/bin/Release/net8.0/SvgRender.dll');
	console.log('building tools/SvgRender (Release)...');
	execFileSync('dotnet', ['build', path.join(repo, 'tools/SvgRender'), '-c', 'Release', '-v', 'q', '-nologo', '-clp:ErrorsOnly'], { stdio: 'inherit' });
	return dll;
}

/** Reads width/height of the root element (user units or px); falls back to the viewBox, then 800x600. */
function intrinsicSize(svg) {
	const root = (svg.match(/<svg\b[^>]*>/) || [''])[0];
	const attr = name => { const m = root.match(new RegExp(`\\s${name}\\s*=\\s*["']\\s*([\\d.]+)(px)?\\s*["']`)); return m ? Math.round(+m[1]) : null; };
	const vb = root.match(/viewBox\s*=\s*["']\s*[-\d.]+[\s,]+[-\d.]+[\s,]+([\d.]+)[\s,]+([\d.]+)/);
	return { width: attr('width') || (vb ? Math.round(+vb[1]) : 800), height: attr('height') || (vb ? Math.round(+vb[2]) : 600) };
}

function ms(value) {
	return value === undefined || value === null ? 'n/a' : (value < 10 ? value.toFixed(1) : Math.round(value)) + ' ms';
}

function ratio(ours, chrome) {
	return ours && chrome ? (ours / chrome).toFixed(1) + '\u00d7' : 'n/a';
}

function escapeHtml(s) {
	return String(s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
}

(async () => {
	const { chromium } = require('playwright');
	const dll = svgRenderDll();
	fs.mkdirSync(path.join(outDir, 'images'), { recursive: true });
	const files = fs.readdirSync(svgDir).filter(f => f.toLowerCase().endsWith('.svg')).sort();
	if (files.length === 0) {
		throw new Error('no .svg files in ' + svgDir);
	}

	const browser = await chromium.launch();
	const rows = [];
	for (const file of files) {
		const name = path.basename(file, path.extname(file));
		const svg = fs.readFileSync(path.join(svgDir, file), 'utf8');
		const { width, height } = intrinsicSize(svg);
		const img = suffix => path.join(outDir, 'images', `${name}-${suffix}.png`);

		// Chrome: inline the SVG into a white page sized to the image.
		const page = await browser.newPage({ viewport: { width, height }, deviceScaleFactor: 1 });
		let t = Date.now();
		await page.setContent(`<!doctype html><html><body style="margin:0;background:white">${svg.replace(/^\s*<\?xml[^>]*>/, '')}</body></html>`);
		await page.waitForTimeout(100);
		await page.screenshot({ path: img('chrome'), clip: { x: 0, y: 0, width, height } });
		const chromeMs = Date.now() - t;
		const chromeTime = iterations > 0 ? await chromeBench(page, svg, width, height, iterations) : null;
		await page.close();

		// Ours (the time includes .NET start-up of the CLI process). Old outputs go first so a failed render is not
		// scored from a previous run.
		fs.rmSync(img('ours'), { force: true });
		fs.rmSync(img('diff'), { force: true });
		t = Date.now();
		let warnings = '';
		try {
			warnings = execFileSync('dotnet', [dll, 'render', path.join(svgDir, file), img('ours'), '--width', width, '--height', height, '--background', 'white'], { encoding: 'utf8' })
				.split('\n').filter(l => l.trim() && !l.includes(': ' + width + 'x' + height)).join('\n');
		} catch (e) {
			warnings = 'render failed: ' + (e.stderr || e.message);
		}
		const oursMs = Date.now() - t;

		let score = 'n/a';
		if (fs.existsSync(img('ours'))) {
			const args = [dll, 'compare', img('chrome'), img('ours'), img('diff')];
			if (threshold) args.push('--threshold', threshold);
			score = execFileSync('dotnet', args, { encoding: 'utf8' }).trim();
		}

		let oursTime = null;
		if (iterations > 0 && fs.existsSync(img('ours'))) {
			oursTime = JSON.parse(execFileSync('dotnet', [dll, 'bench', path.join(svgDir, file), '--width', width, '--height', height, '--iterations', iterations], { encoding: 'utf8' }).trim());
		}

		const pct = (score.match(/score ([\d.]+)%/) || [])[1];
		const timing = oursTime && chromeTime
			? `  parse ${ms(oursTime.loadMs)} vs ${ms(chromeTime.loadMs)}, render ${ms(oursTime.renderMs)} vs ${ms(chromeTime.renderMs)} (${ratio(oursTime.renderMs, chromeTime.renderMs)})`
			: `  (ours ${oursMs} ms incl. start-up, chrome ${chromeMs} ms)`;
		console.log(`${name}: ${pct !== undefined ? pct + '% differing' : score}${timing}`);
		rows.push({ name, file, width, height, score, pct, oursMs, chromeMs, oursTime, chromeTime, warnings, size: fs.statSync(path.join(svgDir, file)).size });
	}

	await browser.close();

	const html = `<!doctype html><html><head><meta charset="utf-8"><title>SVG samples vs Chrome</title>
<style>
body{font:14px system-ui,sans-serif;margin:16px;background:#f4f5f7;color:#1f2d3d}
h2{margin:28px 0 4px}.meta{color:#5a6b7d;margin-bottom:8px}
.row{display:flex;gap:10px;flex-wrap:wrap}.row figure{margin:0;flex:1 1 0;min-width:260px}.row img{max-width:100%;border:1px solid #d8dde6;background:#fff}
figcaption{font-weight:600;margin-bottom:4px}pre{background:#fff;border:1px solid #d8dde6;padding:8px;white-space:pre-wrap}
table{border-collapse:collapse;background:#fff}td,th{border:1px solid #d8dde6;padding:4px 10px;text-align:left}
</style></head><body>
<h1>System.Drawing.Svg vs Chrome</h1>
<p>Score = percentage of differing pixels (threshold and 3&times;3 anti-aliasing tolerance as in the W3C runner). In the diff, yellow is within tolerance and red differs.
</p>
<p>Timing: in-process medians of ${iterations} warm runs. <b>Parse</b> = ours SvgDocument.Load from memory, Chrome image decode.
<b>Render</b> = ours Render onto a cleared 32bpp Bitmap, Chrome drawImage onto a CPU canvas (software rasterization).
<b>First</b> = our first render in a fresh process, including JIT compilation. <b>Slower</b> = our render time / Chrome's.</p>
<table><tr><th rowspan="2">Sample</th><th rowspan="2">Size</th><th rowspan="2">Differing</th><th colspan="2">Parse</th><th colspan="3">Render</th><th rowspan="2">Slower</th></tr>
<tr><th>Ours</th><th>Chrome</th><th>Ours</th><th>Chrome</th><th>Ours first</th></tr>
${rows.map(r => { const o = r.oursTime || {}, c = r.chromeTime || {}; return `<tr><td><a href="#${escapeHtml(r.name)}">${escapeHtml(r.file)}</a></td><td>${(r.size / 1024).toFixed(0)} KB</td><td>${r.pct !== undefined ? r.pct + '%' : 'n/a'}</td><td>${ms(o.loadMs)}</td><td>${ms(c.loadMs)}</td><td>${ms(o.renderMs)}</td><td>${ms(c.renderMs)}</td><td>${ms(o.coldRenderMs)}</td><td>${ratio(o.renderMs, c.renderMs)}</td></tr>`; }).join('\n')}
</table>
${rows.map(r => `<h2 id="${escapeHtml(r.name)}">${escapeHtml(r.file)}</h2><div class="meta">${r.width}&times;${r.height} &middot; ${escapeHtml(r.score)}</div>
<div class="row">${['chrome', 'ours', 'diff'].map((s, i) => `<figure><figcaption>${['Chrome', 'System.Drawing.Svg on SDM', 'Difference'][i]}</figcaption><img src="images/${encodeURIComponent(r.name)}-${s}.png" alt=""></figure>`).join('')}</div>
${r.warnings ? `<pre>${escapeHtml(r.warnings)}</pre>` : ''}`).join('\n')}
</body></html>`;
	fs.writeFileSync(path.join(outDir, 'index.html'), html);
	console.log('report: ' + path.join(outDir, 'index.html'));
})().catch(e => { console.error(e); process.exit(1); });
