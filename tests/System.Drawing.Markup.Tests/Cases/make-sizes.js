// Copyright (c) Ice Tea Group LLC.
//
// Measures the snippets of sizes.json in Chromium, and writes the size of each one back. Needs Playwright.
//
//   node tests/System.Drawing.Markup.Tests/Cases/make-sizes.js
//
// A snippet has a name, its html, the width it is laid out in (300 when not given, or "max-content"), the size of its font (14) and
// whether SDM has no image yet for its sources ("noImage"; Chromium always has it). The size is that of a block which
// keeps the margins of its content, with what goes past its right edge.
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

const root = path.join(__dirname, '../../..');
const file = path.join(__dirname, 'sizes.json');
const data = (name, type) => `data:${type};base64,${fs.readFileSync(name).toString('base64')}`;
const face = (family, name, style = '') => `@font-face { font-family: '${family}'; src: url(${data(path.join(root, name), 'font/ttf')}); ${style} }`;
const styles = [
	face('Liberation Sans', 'Resources/LiberationSans-Regular.ttf'),
	face('Liberation Sans', 'Resources/LiberationSans-Bold.ttf', 'font-weight: bold'),
	face('Liberation Sans', 'Resources/LiberationSans-Italic.ttf', 'font-style: italic'),
	face('Liberation Sans', 'Resources/LiberationSans-BoldItalic.ttf', 'font-weight: bold; font-style: italic'),
	face('Cmp Mono', 'tools/CssTextCompare/fonts/mono-r.ttf'),
	face('Cmp Mono', 'tools/CssTextCompare/fonts/mono-b.ttf', 'font-weight: bold'),
	"body { margin: 0 } code, kbd, samp, tt, pre { font-family: 'Cmp Mono'; font-size: inherit }",
].join('\n');

(async () => {
	const snippets = JSON.parse(fs.readFileSync(file, 'utf8'));
	const image = data(path.join(__dirname, 'photo.png'), 'image/png');
	const browser = await chromium.launch();
	const page = await browser.newPage({ viewport: { width: 1200, height: 800 } });
	await page.setContent(`<!DOCTYPE html><style>${styles}</style><b>a</b><i>a</i><b><i>a</i></b>a<pre>a<b>a</b></pre><div id="host"></div>`);
	await page.evaluate(() => document.fonts.ready);
	for (const item of snippets) {
		const size = await page.evaluate(async ({ html, width, size }) => {
			const host = document.getElementById('host');
			host.style.cssText = `display: flow-root; width: ${width}; font: ${size}px 'Liberation Sans'`;
			host.innerHTML = html;
			await Promise.all([...host.querySelectorAll('img')].map(i => i.decode()));
			const bounds = host.getBoundingClientRect();
			return [Math.max(bounds.width, host.scrollWidth), Math.round(bounds.height * 100) / 100];
		}, { html: item.html.replace(/photo\.png/g, image), width: item.width === 'max-content' ? item.width : `${item.width ?? 300}px`, size: item.size || 14 });
		item.chromium = size;
	}

	fs.writeFileSync(file, `[\n${snippets.map(s => '\t' + JSON.stringify(s)).join(',\n')}\n]\n`);
	console.log(`${snippets.length} snippets measured in Chromium ${browser.version()}`);
	await browser.close();
})();
