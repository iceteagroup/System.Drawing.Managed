// Copyright (c) Ice Tea Group LLC.
//
// Makes the images of Chromium the cases are compared with. Needs Playwright.
//
//   mkdir /tmp/pages
//   MARKUP_HTML=/tmp/pages dotnet test tests/System.Drawing.Markup.Tests -f net10.0 --filter ReferenceTests
//   node tests/System.Drawing.Markup.Tests/Cases/make-references.js /tmp/pages
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');

const pages = process.argv[2];
const root = path.join(__dirname, '../../..');
const data = (file, type) => `data:${type};base64,${fs.readFileSync(file).toString('base64')}`;
const face = (family, file, style = '') => `@font-face { font-family: '${family}'; src: url(${data(path.join(root, file), 'font/ttf')}); ${style} }`;
const fonts = [
	face('Liberation Sans', 'Resources/LiberationSans-Regular.ttf'),
	face('Liberation Sans', 'Resources/LiberationSans-Bold.ttf', 'font-weight: bold'),
	face('Liberation Sans', 'Resources/LiberationSans-Italic.ttf', 'font-style: italic'),
	face('Liberation Sans', 'Resources/LiberationSans-BoldItalic.ttf', 'font-weight: bold; font-style: italic'),
	face('Cmp Mono', 'tools/CssTextCompare/fonts/mono-r.ttf'),
	face('Cmp Mono', 'tools/CssTextCompare/fonts/mono-b.ttf', 'font-weight: bold'),
].join('\n');

(async () => {
	const browser = await chromium.launch();
	for (const file of fs.readdirSync(pages).filter(f => f.endsWith('.html'))) {
		const name = file.slice(0, -5);
		const width = Number(name.split('-').pop());
		const page = await browser.newPage({ viewport: { width, height: 10 } });
		const html = fs.readFileSync(path.join(pages, file), 'utf8').replace(/photo\.png/g, data(path.join(__dirname, 'photo.png'), 'image/png'));
		await page.setContent(html.replace('<style>', `<style>${fonts}\n`));
		await page.evaluate(() => document.fonts.ready);
		// The body keeps the margins of its content, as a document of its own does.
		await page.addStyleTag({ content: 'body { display: flow-root }' });
		await page.waitForTimeout(50);
		const height = await page.evaluate(() => Math.round(document.body.getBoundingClientRect().height));
		await page.screenshot({ path: path.join(__dirname, `${name}.png`), clip: { x: 0, y: 0, width, height }, fullPage: true });
		console.log(name, height);
		await page.close();
	}

	await browser.close();
})();
