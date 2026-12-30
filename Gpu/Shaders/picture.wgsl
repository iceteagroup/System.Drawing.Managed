// The shapes of a picture. SDM rasterizes them; the GPU works out their colours and blends them. An instance is a
// rectangle with one coverage or a coverage per pixel. Colours are premultiplied, in levels (0 to 255) until the end, and
// every product is rounded as in PixelMath, so the pixels are those of the CPU to about a level per blend.
struct Globals { size: vec2<f32>, opaque: u32, unused: u32 }
struct Instance { xy: u32, wh: u32, paint: u32, coverage: u32 }
struct Paint {
	kind: u32, color: u32, offset: u32, stride: u32,
	a: vec4<i32>,           // The texels of an image (xy), its filter (z); how to blend with fsRead (w).
	whole: vec2<i32>,       // The texel at the anchor: whole texels
	fraction: vec2<f32>,    // and the rest.
	matrix: vec4<f32>,
	anchor: vec2<i32>,
	scale: vec2<f32>,
}

const SOLID = 0u;
const GRADIENT = 1u;
const COPY = 2u;            // Pixels in data,
const SAMPLE = 3u;          // or sampled from there;
const COPY_PICTURE = 4u;    // the same from the texture of another picture.
const SAMPLE_PICTURE = 5u;
const TINT = 6u;            // The alpha of the pixels in data times a colour.

const RADIAL = 7u;          // A table by the distance from the centre.

const CONSTANT = 0x80000000u;

@group(0) @binding(0) var<uniform> globals: Globals;
@group(0) @binding(1) var<storage, read> instances: array<Instance>;
@group(0) @binding(2) var<storage, read> paints: array<Paint>;
@group(0) @binding(3) var<storage, read> data: array<u32>;
@group(0) @binding(4) var image: texture_2d<f32>;
@group(0) @binding(5) var before: texture_2d<f32>;
@group(0) @binding(6) var softened: texture_2d<f32>;
@group(0) @binding(7) var linearly: sampler;

struct Varying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) origin: vec2<u32>,
	@location(1) @interpolate(flat) width: u32,
	@location(2) @interpolate(flat) paint: u32,
	@location(3) @interpolate(flat) coverage: u32,
}

@vertex
fn vs(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> Varying {
	let i = instances[index];
	var v: Varying;
	v.origin = vec2<u32>(i.xy & 0xffffu, i.xy >> 16u);
	v.width = i.wh & 0xffffu;
	let at = vec2<f32>(v.origin + vec2<u32>(v.width, i.wh >> 16u) * vec2<u32>(corner & 1u, corner >> 1u));
	v.position = vec4<f32>(at.x / globals.size.x * 2.0 - 1.0, 1.0 - at.y / globals.size.y * 2.0, 0.0, 1.0);
	v.paint = i.paint;
	v.coverage = i.coverage;
	return v;
}

fn unpack(c: u32) -> vec4<f32> {
	return vec4<f32>(vec4<u32>((c >> 16u) & 0xffu, (c >> 8u) & 0xffu, c & 0xffu, c >> 24u));
}

fn coverageAt(v: Varying) -> f32 {
	if ((v.coverage & CONSTANT) != 0u) { return f32(v.coverage & 0xffu); }
	let at = vec2<u32>(v.position.xy) - v.origin;
	let o = v.coverage + at.y * v.width + at.x;
	return f32((data[o >> 2u] >> ((o & 3u) * 8u)) & 0xffu);
}

fn gradient(p: Paint, x: vec2<i32>) -> vec4<f32> {
	let phase = u32(p.a.x) + u32(x.x) * u32(p.a.y) + u32(x.y) * u32(p.a.z);
	return unpack(data[p.offset + (phase >> p.stride)]);
}

// PathGradientPaint for an ellipse. The colours are by distance or, when p.stride is 1, by direction.
fn radial(p: Paint, x: vec2<i32>) -> vec4<f32> {
	let d = vec2<f32>(x - p.anchor) + 0.5 - p.fraction;
	let u = vec2<f32>(d.x * p.matrix.x + d.y * p.matrix.z, d.x * p.matrix.y + d.y * p.matrix.w);
	// The distance from the focus (p.scale) relative to that of the edge of the circle in the same direction.
	let f = dot(p.scale, u);
	let rest = 1.0 - dot(p.scale, p.scale);
	let r = (f + sqrt(f * f + dot(u, u) * rest)) / rest;
	if (r > 1.0) { return vec4<f32>(0.0); }
	if (p.stride == 1u) { return unpack(data[p.offset + u32(fract(atan2(u.y, u.x) / 6.283185307) * 1024.0 + 0.5)]); }
	return unpack(data[p.offset + u32((1.0 - r) * 1024.0 + 0.5)]);
}

fn texel(p: Paint, t: vec2<i32>) -> vec4<f32> {
	if (t.x < 0 || t.y < 0 || t.x >= p.a.x || t.y >= p.a.y) { return vec4<f32>(0.0); }
	if (p.kind == SAMPLE_PICTURE) { return floor(textureLoad(image, t + vec2<i32>(i32(p.offset), i32(p.stride)), 0) * 255.0 + 0.5); }
	return unpack(data[p.offset + u32(t.y) * p.stride + u32(t.x)]);
}

fn weight(filter_: i32, d: f32) -> f32 {
	let t = abs(d);
	if (filter_ == 2) { return max(0.0, 1.0 - t); }
	if (t < 1.0) { return (1.5 * t - 2.5) * t * t + 1.0; }
	if (t < 2.0) { return ((-0.5 * t + 2.5) * t - 4.0) * t + 2.0; }
	return 0.0;
}

// The filters of ImageSampler.
fn sample(p: Paint, x: vec2<i32>) -> vec4<f32> {
	let d = vec2<f32>(x - p.anchor);
	let u = p.fraction + vec2<f32>(d.x * p.matrix.x + d.y * p.matrix.z, d.x * p.matrix.y + d.y * p.matrix.w);
	if (p.a.z == 0) { return texel(p, p.whole + vec2<i32>(floor(u + 0.5))); }
	let base = floor(u);
	let t = p.whole + vec2<i32>(base);
	if (p.a.z == 1) {
		let f = round((u - base) * 256.0);
		let top = floor((texel(p, t) * (256.0 - f.x) + texel(p, t + vec2<i32>(1, 0)) * f.x + 128.0) / 256.0);
		let bottom = floor((texel(p, t + vec2<i32>(0, 1)) * (256.0 - f.x) + texel(p, t + vec2<i32>(1, 1)) * f.x + 128.0) / 256.0);
		return floor((top * (256.0 - f.y) + bottom * f.y + 128.0) / 256.0);
	}
	let radius = select(2.0, 1.0, p.a.z == 2) * p.scale;
	let r = u - base;
	let first = vec2<i32>(floor(r - radius)) + 1;
	let last = vec2<i32>(floor(r + radius));
	var total = vec2<f32>(0.0);
	for (var i = first.x; i <= last.x; i++) { total.x += weight(p.a.z, (f32(i) - r.x) / p.scale.x); }
	for (var j = first.y; j <= last.y; j++) { total.y += weight(p.a.z, (f32(j) - r.y) / p.scale.y); }
	total = select(vec2<f32>(1.0), total, p.scale > vec2<f32>(1.0));
	var sum = vec4<f32>(0.0);
	for (var j = first.y; j <= last.y; j++) {
		let wy = weight(p.a.z, (f32(j) - r.y) / p.scale.y);
		if (wy == 0.0) { continue; }
		var row = vec4<f32>(0.0);
		for (var i = first.x; i <= last.x; i++) {
			row += texel(p, t + vec2<i32>(i, j)) * weight(p.a.z, (f32(i) - r.x) / p.scale.x);
		}
		sum += row * wy;
	}
	sum /= total.x * total.y;
	let a = floor(clamp(sum.w, 0.0, 255.0) + 0.5);
	return vec4<f32>(floor(clamp(sum.xyz, vec3<f32>(0.0), vec3<f32>(a)) + 0.5), a);
}

// The colours that need no arithmetic per texel.
fn plain(p: Paint, x: vec2<i32>) -> vec4<f32> {
	switch (p.kind) {
		case GRADIENT: { return gradient(p, x); }
		case RADIAL: { return radial(p, x); }
		case COPY: { return unpack(data[p.offset + u32(x.y - p.anchor.y) * p.stride + u32(x.x - p.anchor.x)]); }
		case COPY_PICTURE: { return textureLoad(image, x - p.anchor, 0) * 255.0; }
		case TINT: { return floor(unpack(p.color) * (unpack(data[p.offset + u32(x.y - p.anchor.y) * p.stride + u32(x.x - p.anchor.x)]).w / 255.0) + 0.5); }
		default: { return unpack(p.color); }
	}
}

fn color(p: Paint, x: vec2<i32>) -> vec4<f32> {
	if (p.kind == SAMPLE || p.kind == SAMPLE_PICTURE) { return sample(p, x); }
	return plain(p, x);
}

fn scaled(c: vec4<f32>, coverage: f32) -> vec4<f32> {
	return floor(c * coverage / 255.0 + 0.5) / 255.0;
}

@fragment
fn fsBlend(v: Varying) -> @location(0) vec4<f32> {
	let coverage = coverageAt(v);
	if (coverage == 0.0) { discard; }
	return scaled(color(paints[v.paint], vec2<i32>(v.position.xy)), coverage);
}

// Large rectangles: most of the pixels of a picture, with a short program.
@fragment
fn fsPlain(v: Varying) -> @location(0) vec4<f32> {
	return scaled(plain(paints[v.paint], vec2<i32>(v.position.xy)), f32(v.coverage & 0xffu));
}

@fragment
fn fsReplace(v: Varying) -> @location(0) vec4<f32> {
	let c = color(paints[v.paint], vec2<i32>(v.position.xy)) / 255.0;
	return vec4<f32>(c.xyz, select(c.w, 1.0, globals.opaque != 0u));
}

// The coverage of a box from its half size; its edges are those of an area of one pixel.
fn boxCoverage(p: vec2<f32>, h: vec2<f32>) -> f32 {
	let c = clamp(min(p + 0.5, h) - max(p - 0.5, -h), vec2<f32>(0.0), vec2<f32>(1.0));
	return c.x * c.y;
}

fn roundCoverage(p: vec2<f32>, h: vec2<f32>, r: vec2<f32>) -> f32 {
	if (h.x <= 0.0 || h.y <= 0.0) { return 0.0; }
	let straight = boxCoverage(p, h);
	let q = abs(p) - h + r;
	if (r.x <= 0.0 || r.y <= 0.0 || ((q.x <= 0.0 || q.y <= 0.0) && any(r < h))) { return straight; }
	// The distance to the ellipse of the corner, from its equation and the slope of that.
	let k = q / r;
	let l = length(k);
	// A dot smaller than a pixel covers its area.
	let dot_ = select(1.0, mix(0.7854, 1.0, clamp(4.0 * max(h.x, h.y) - 2.0, 0.0, 1.0)), all(r >= h));
	return min(straight * dot_, clamp(0.5 - (l - 1.0) * l / max(length(k / r), 1e-6), 0.0, 1.0));
}

// The error function (Abramowitz and Stegun, 7.1.27).
fn erf(x: vec2<f32>) -> vec2<f32> {
	let a = abs(x);
	var d = 1.0 + (0.278393 + (0.230389 + (0.000972 + 0.078108 * a) * a) * a) * a;
	d = d * d;
	return sign(x) * (1.0 - 1.0 / (d * d));
}

// The blur of a line from -e to e.
fn softSpan(x: f32, e: f32, sigma: f32) -> f32 {
	let v = erf(vec2<f32>(x + e, x - e) * (0.70710678 / sigma));
	return 0.5 * (v.x - v.y);
}

// The blur of a box with round corners: exact along x, summed up along y.
fn softCoverage(p: vec2<f32>, h: vec2<f32>, r: vec2<f32>, sigma: f32) -> f32 {
	if (h.x <= 0.0 || h.y <= 0.0) { return 0.0; }
	if (r.x <= 0.0 || r.y <= 0.0) { return softSpan(p.x, h.x, sigma) * softSpan(p.y, h.y, sigma); }
	let low = max(-h.y, p.y - 3.0 * sigma);
	let high = min(h.y, p.y + 3.0 * sigma);
	if (high <= low) { return 0.0; }
	let step = (high - low) / 8.0;
	var sum = 0.0;
	for (var i = 0; i < 8; i++) {
		let y = low + (f32(i) + 0.5) * step;
		let k = max(abs(y) - h.y + r.y, 0.0) / r.y;
		let e = h.x - r.x + r.x * sqrt(max(1.0 - k * k, 0.0));
		let d = (y - p.y) / sigma;
		sum += exp(-0.5 * d * d) * softSpan(p.x, e, sigma);
	}
	return sum * step * 0.39894228 / sigma;
}

fn number(at: u32) -> f32 { return bitcast<f32>(data[at]); }
fn pair(at: u32) -> vec2<f32> { return vec2<f32>(number(at), number(at + 1u)); }

// GpuShape: the coverage from 0 to 1.
fn shapeCoverage(at: u32, x: vec2<f32>) -> f32 {
	let kind = data[at + 12u];
	if (kind == 2u) {
		return textureSampleLevel(softened, linearly, (x * number(at + 14u) + pair(at)) / vec2<f32>(textureDimensions(softened)), 0.0).r;
	}
	let d = x - pair(at);
	if (kind == 1u) {
		let t = min(length(d) * number(at + 14u), 255.0);
		let i = u32(min(t, 254.0));
		let table = data[at + 13u] + i;
		return mix(number(table), number(table + 1u), t - f32(i));
	}
	let axis = pair(at + 2u);
	let p = vec2<f32>(dot(d, axis), d.y * axis.x - d.x * axis.y);
	let half = pair(at + 4u);
	let radii = pair(at + 6u);
	let line = number(at + 10u);
	let sigma = number(at + 11u);
	if (sigma > 0.0) {
		var c = softCoverage(p, half, radii, sigma);
		if (line > 0.0) { c -= softCoverage(p, half - line, pair(at + 8u), sigma); }
		return max(c, 0.0);
	}
	var c = roundCoverage(p, half, radii);
	if (line > 0.0) { c -= roundCoverage(p, half - line, pair(at + 8u)); }
	return max(c, 0.0);
}

@fragment
fn fsShape(v: Varying) -> @location(0) vec4<f32> {
	let coverage = shapeCoverage(v.coverage & 0x3fffffffu, v.position.xy);
	if (coverage <= 0.0) { discard; }
	return scaled(color(paints[v.paint], vec2<i32>(v.position.xy)), coverage * 255.0);
}

fn linear(c: vec3<f32>) -> vec3<f32> {
	let v = c / 255.0;
	return select(pow((v + 0.055) / 1.055, vec3<f32>(2.4)), v / 12.92, v <= vec3<f32>(0.04045));
}

fn encoded(l: vec3<f32>) -> vec3<f32> {
	let c = clamp(l, vec3<f32>(0.0), vec3<f32>(1.0));
	return floor(select(1.055 * pow(c, vec3<f32>(1.0 / 2.4)) - 0.055, c * 12.92, c <= vec3<f32>(0.0031308)) * 255.0 + 0.5);
}

fn straight(c: vec4<f32>) -> vec3<f32> {
	return min(floor(c.xyz * 255.0 / max(c.w, 1.0) + 0.5), vec3<f32>(255.0));
}

// GammaMath.Blend.
fn blendLinear(d: vec4<f32>, s: vec4<f32>, coverage: f32, copy: bool) -> vec4<f32> {
	let ws = s.w / 255.0 * coverage / 255.0;
	let wd = d.w / 255.0 * select(1.0 - ws, 1.0 - coverage / 255.0, copy);
	if (!copy && ws == 0.0) { return d; }
	let a = ws + wd;
	if (a <= 0.0) { return vec4<f32>(0.0); }
	let c = encoded((linear(straight(s)) * ws + linear(straight(d)) * wd) / a);
	let alpha = floor(a * 255.0 + 0.5);
	return vec4<f32>(floor(c * alpha / 255.0 + 0.5), alpha);
}

fn encode(table: u32, v: f32) -> i32 {
	let i = u32(v);
	return i32((data[table + (i >> 1u)] >> ((i & 1u) * 16u)) & 0xffffu);
}

// Compositor.Blend of a glyph: one channel, through the tables of the text gamma when there are any.
fn textChannel(table: u32, d: f32, s: f32, a: f32) -> f32 {
	if (a == 0.0) { return d; }
	if (table == 0u) { return d + sign(s - d) * floor((abs(s - d) * a + 127.0) / 255.0); }
	let i = u32((encode(table, d) * (255 - i32(a)) + encode(table, s) * i32(a) + 127) / 255);
	return f32((data[table + 128u + (i >> 2u)] >> ((i & 3u) * 8u)) & 0xffu);
}

// The blends that need the pixels before: glyphs by channel, linear light, and a partial coverage that replaces.
@fragment
fn fsRead(v: Varying) -> @location(0) vec4<f32> {
	let p = paints[v.paint];
	let x = vec2<i32>(v.position.xy);
	let d = floor(textureLoad(before, x, 0) * 255.0 + 0.5);
	if (p.a.w == 4) {
		let at = vec2<u32>(v.position.xy) - v.origin;
		let c = unpack(data[v.coverage + at.y * v.width + at.x]);
		if (all(c == vec4<f32>(0.0))) { discard; }
		let s = unpack(p.color);
		if (d.w != 255.0) {
			let m = vec4<f32>(floor(s.xyz * s.w / 255.0 + 0.5), s.w);
			let k = floor(m * c.w / 255.0 + 0.5);
			return (k + floor(d * (255.0 - k.w) / 255.0 + 0.5)) / 255.0;
		}
		let a = floor((c.xyz * s.w + 127.0) / 255.0);
		return vec4<f32>(textChannel(p.offset, d.x, s.x, a.x), textChannel(p.offset, d.y, s.y, a.y), textChannel(p.offset, d.z, s.z, a.z), 255.0) / 255.0;
	}
	let coverage = coverageAt(v);
	if (coverage == 0.0) { discard; }
	let s = color(p, x);
	var c: vec4<f32>;
	if (p.a.w == 1) {
		c = floor(s * coverage / 255.0 + 0.5) + floor(d * (255.0 - coverage) / 255.0 + 0.5);
	} else if (coverage == 255.0 && s.w == 255.0) {
		c = s;
	} else {
		c = blendLinear(d, s, coverage, p.a.w == 3);
	}
	if (globals.opaque != 0u) { c.w = 255.0; }
	return c / 255.0;
}
