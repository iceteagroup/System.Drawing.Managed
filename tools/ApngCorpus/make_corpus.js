// Copyright (c) Ice Tea Group LLC.
//
// Writes the animated PNG corpus of tests/System.Drawing.Engine.Tests/Codecs/Apng: small files that combine every
// dispose and blend operation, and the frames Chromium decodes from each (its ImageDecoder), below each other in
// <name>.frames.png.
//
// Usage: node make_corpus.js <out-dir>     (needs the playwright package with its Chromium)
const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');
const zlib = require('zlib');

const out = process.argv[2];
let seed = 1;
const random = n => (seed = (seed * 48271) % 2147483647) % n;

function chunk(type, data) {
	const body = Buffer.concat([Buffer.from(type, 'latin1'), data]);
	const result = Buffer.alloc(body.length + 8);
	result.writeUInt32BE(data.length, 0);
	body.copy(result, 4);
	result.writeUInt32BE(zlib.crc32(body), body.length + 4);
	return result;
}

function u32(...values) {
	const b = Buffer.alloc(values.length * 4);
	values.forEach((v, i) => b.writeUInt32BE(v, i * 4));
	return b;
}

// frames: { x, y, w, h, num, den, dispose, blend, pixels(x, y) => bytes }
function apng(name, w, h, colorType, depth, frames, { plays = 0, still = null, chunks = [] } = {}) {
	const compress = f => {
		const rows = [];
		for (let y = 0; y < f.h; y++) {
			rows.push(0);
			for (let x = 0; x < f.w; x++) {
				rows.push(...f.pixels(x, y));
			}
		}
		return zlib.deflateSync(Buffer.from(rows));
	};
	const parts = [Buffer.from([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
		chunk('IHDR', Buffer.concat([u32(w, h), Buffer.from([depth, colorType, 0, 0, 0])])), ...chunks, chunk('acTL', u32(frames.length, plays))];
	let sequence = 0;
	if (still) {
		parts.push(chunk('IDAT', compress(still)));
	}
	frames.forEach((f, i) => {
		const tail = Buffer.from([f.num >> 8, f.num & 255, f.den >> 8, f.den & 255, f.dispose, f.blend]);
		parts.push(chunk('fcTL', Buffer.concat([u32(sequence++, f.w, f.h, f.x, f.y), tail])));
		const data = compress(f);
		if (i === 0 && !still) {
			parts.push(chunk('IDAT', data));
			return;
		}
		for (let p = 0; p < data.length; p += 300) {
			parts.push(chunk('fdAT', Buffer.concat([u32(sequence++), data.subarray(p, p + 300)])));
		}
	});
	parts.push(chunk('IEND', Buffer.alloc(0)));
	fs.writeFileSync(path.join(out, name), Buffer.concat(parts));
}

function disc(x, y, w, h, color, alpha) {
	const d = ((x + 0.5 - w / 2) / (w / 2)) ** 2 + ((y + 0.5 - h / 2) / (h / 2)) ** 2;
	return [...color, Math.max(0, Math.min(255, Math.round((1 - d) * alpha * 2)))];
}

function frames(w, h, count, pixel) {
	const list = [];
	for (let i = 0; i < count; i++) {
		// Every dispose and blend operation comes up; frame 0 covers the canvas.
		const fw = i ? 8 + random(w - 8) : w, fh = i ? 8 + random(h - 8) : h;
		list.push({ x: random(w - fw + 1), y: random(h - fh + 1), w: fw, h: fh, num: 1 + random(9), den: [0, 10, 100, 1000][i % 4], dispose: i % 3, blend: (i >> 1) & 1, pixels: pixel(i, fw, fh) });
	}
	return list;
}

const color = () => [random(256), random(256), random(256)];
const discs = (i, w, h) => { const c = color(), a = [255, 128, 60][i % 3]; return (x, y) => disc(x, y, w, h, c, a); };
apng('rgba.png', 40, 28, 6, 8, frames(40, 28, 12, discs));
apng('hidden-still.png', 40, 28, 6, 8, frames(40, 28, 12, discs), { plays: 3, still: { w: 40, h: 28, pixels: () => [255, 0, 0, 255] } });
apng('palette.png', 32, 24, 3, 8, frames(32, 24, 6, () => () => [random(4)]), {
	chunks: [chunk('PLTE', Buffer.from([255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0])), chunk('tRNS', Buffer.from([0, 128]))],
});
apng('gray16.png', 32, 24, 0, 16, frames(32, 24, 6, () => () => [random(256), random(256)]));

(async () => {
	const browser = await chromium.launch();
	const page = await browser.newPage();
	await page.route('http://localhost/*', r => r.fulfill({ body: '<html></html>', contentType: 'text/html' }));
	await page.goto('http://localhost/'); // ImageDecoder needs a secure context.
	for (const name of ['rgba.png', 'hidden-still.png', 'palette.png', 'gray16.png']) {
		const url = await page.evaluate(async data => {
			const decoder = new ImageDecoder({ data: Uint8Array.from(atob(data), c => c.charCodeAt(0)), type: 'image/png' });
			await decoder.tracks.ready;
			await decoder.completed;
			const count = decoder.tracks.selectedTrack.frameCount;
			let canvas, g;
			for (let i = 0; i < count; i++) {
				const { image } = await decoder.decode({ frameIndex: i });
				if (!canvas) {
					canvas = document.createElement('canvas');
					canvas.width = image.displayWidth;
					canvas.height = image.displayHeight * count;
					g = canvas.getContext('2d');
				}
				g.drawImage(image, 0, i * image.displayHeight);
			}
			return canvas.toDataURL('image/png');
		}, fs.readFileSync(path.join(out, name)).toString('base64'));
		fs.writeFileSync(path.join(out, name.replace('.png', '.frames.png')), Buffer.from(url.split(',')[1], 'base64'));
	}
	await browser.close();
})();
