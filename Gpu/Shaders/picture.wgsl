// The shapes of a picture. SDM rasterizes them; the GPU works out their colours and blends them. An instance is a
// rectangle with one coverage or a coverage per pixel. Colours are premultiplied, in levels (0 to 255) until the end, and
// every product is rounded as in PixelMath, so the pixels are those of the CPU to about a level per blend.
struct Globals { size: vec2<f32>, opaque: u32, unused: u32 }
struct Instance { xy: u32, wh: u32, paint: u32, coverage: u32 }
struct Paint {
	kind: u32, color: u32, offset: u32, stride: u32,        // The colour is the size of the texture for SAMPLE_PICTURE.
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
const SCALE_PICTURE = 8u;   // COPY_PICTURE times p.matrix or, when p.stride is 1, its alpha times p.matrix.
const LINE = 9u;            // A table by the position on a line,
const CIRCLE = 10u;         // or between a point and a circle.
const TILE = 11u;           // A texture, or pixels in data, on tiles.
const FAN = 12u;            // Triangles around a point, with a colour per corner.
const HATCH = 13u;          // Eight by eight pixels in data that repeat.

const CONSTANT = 0x80000000u;

// The corner of an instance, in pixels. Those of pieces with sides that are not upright are in data. Pieces of joined rows
// go from a quarter of the first row to three quarters of the last one: they cover the centres of the same pixels.
fn place(i: Instance, corner: u32) -> vec2<f32> {
	let side = vec2<u32>(corner & 1u, corner >> 1u);
	let at = vec2<f32>(vec2<u32>(i.xy & 0xffffu, i.xy >> 16u) + vec2<u32>(i.wh & 0xffffu, i.wh >> 16u) * side);
	if ((i.coverage & 0xe0000000u) != 0xa0000000u) { return at; }
	let to = ((i.coverage >> 8u) & 0x1fffffu) * 4u + corner * 2u;
	return vec2<f32>(vec2<i32>(bitcast<i32>(data[to]), bitcast<i32>(data[to + 1u]))) / 256.0;
}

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
	@location(2) @interpolate(flat) coverage: u32,

	// The paint: see GpuShaderText for where the pixels get it from.
	@location(3) @interpolate(flat) head: vec4<u32>,
	@location(4) @interpolate(flat) a: vec4<i32>,
	@location(5) @interpolate(flat) whole: vec4<i32>,
	@location(6) @interpolate(flat) fraction: vec4<f32>,
	@location(7) @interpolate(flat) transform: vec4<f32>,
}

fn cornerOf(index: u32, corner: u32) -> Varying {
	let i = instances[index];
	var v: Varying;
	v.origin = vec2<u32>(i.xy & 0xffffu, i.xy >> 16u);
	v.width = i.wh & 0xffffu;
	let at = place(i, corner);
	v.position = vec4<f32>(at.x / globals.size.x * 2.0 - 1.0, 1.0 - at.y / globals.size.y * 2.0, 0.0, 1.0);
	v.coverage = i.coverage;
	let p = paints[i.paint];
	v.head = vec4<u32>(p.kind, p.color, p.offset, p.stride);
	v.a = p.a;
	v.whole = vec4<i32>(p.whole, p.anchor);
	v.fraction = vec4<f32>(p.fraction, p.scale);
	v.transform = p.matrix;
	return v;
}

@vertex
fn vs(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> Varying { return cornerOf(index, corner); }

// A shape and its paint.
struct ShapeVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) center: vec4<f32>,     // And the axis,
	@location(1) @interpolate(flat) halfSize: vec4<f32>,   // the radii,
	@location(2) @interpolate(flat) hole: vec4<f32>,       // the line and the deviation of GpuShape.
	@location(3) @interpolate(flat) kind: vec4<u32>,
	@location(4) @interpolate(flat) head: vec4<u32>,
	@location(5) @interpolate(flat) a: vec4<i32>,
	@location(6) @interpolate(flat) whole: vec4<i32>,
	@location(7) @interpolate(flat) fraction: vec4<f32>,
	@location(8) @interpolate(flat) transform: vec4<f32>,
}

// A shape with one colour.
struct SolidShapeVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) center: vec4<f32>,
	@location(1) @interpolate(flat) halfSize: vec4<f32>,
	@location(2) @interpolate(flat) hole: vec4<f32>,
	@location(3) @interpolate(flat) kind: vec4<u32>,
	@location(4) @interpolate(flat) color: vec4<f32>,
}

fn shapeOf(index: u32, corner: u32) -> ShapeVarying {
	let v = cornerOf(index, corner);
	let at = v.coverage & 0x3fffffffu;
	var s: ShapeVarying;
	s.position = v.position;
	s.center = vec4<f32>(pair(at), pair(at + 2u));
	s.halfSize = vec4<f32>(pair(at + 4u), pair(at + 6u));
	s.hole = vec4<f32>(pair(at + 8u), pair(at + 10u));
	s.kind = vec4<u32>(data[at + 12u], data[at + 13u], data[at + 14u], 0u);
	s.head = v.head;
	s.a = v.a;
	s.whole = v.whole;
	s.fraction = v.fraction;
	s.transform = v.transform;
	return s;
}

@vertex
fn vsShape(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> ShapeVarying { return shapeOf(index, corner); }

@vertex
fn vsSolidShape(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> SolidShapeVarying {
	let s = shapeOf(index, corner);
	return SolidShapeVarying(s.position, s.center, s.halfSize, s.hole, s.kind, unpack(s.head.y));
}

fn paintOf(v: Varying) -> Paint {
	return Paint(v.head.x, v.head.y, v.head.z, v.head.w, v.a, v.whole.xy, v.fraction.xy, v.transform, v.whole.zw, v.fraction.zw);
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
	var r = length(u);
	if (any(p.scale != vec2<f32>(0.0))) {
		let f = dot(p.scale, u);
		let rest = 1.0 - dot(p.scale, p.scale);
		r = (f + sqrt(f * f + r * r * rest)) / rest;
	}
	if (r > 1.0) { return vec4<f32>(0.0); }
	if (p.stride == 1u) { return unpack(data[p.offset + u32(fract(atan2(u.y, u.x) / 6.283185307) * 1024.0 + 0.5)]); }
	return unpack(data[p.offset + u32((1.0 - r) * 1024.0 + 0.5)]);
}

// PathGradientPaint for a polygon: p.a.x triangles from p.stride on, and the colours (p.a.y is 1) or the factors by the
// position between the edge and the centre.
fn fan(p: Paint, x: vec2<i32>) -> vec4<f32> {
	let d = vec2<f32>(x - p.anchor) + 0.5 - p.fraction;
	let count = u32(p.a.x);
	// The triangle the pixel is in, or the next one when it is on a side.
	var best = 0u;
	var most = -1e30;
	var share = vec2<f32>(0.0);
	for (var i = 0u; i < count; i++) {
		let at = p.stride + 8u * i;
		let s = vec2<f32>(dot(d, pair(at)), dot(d, pair(at + 2u)));
		let least = min(s.x, s.y);
		if (least > most && any(pair(at) != vec2<f32>(0.0))) { most = least; best = i; share = s; }
	}
	share = max(share, vec2<f32>(0.0));
	let sum = share.x + share.y;
	if (sum > 1.00001) { return vec4<f32>(0.0); }
	let level = select((sum - p.scale.x) / (1.0 - p.scale.x), 0.0, p.scale.x >= 1.0);
	let entry = p.offset + u32((1.0 - clamp(level, 0.0, 1.0)) * 1024.0 + 0.5);
	if (p.a.y == 1) { return unpack(data[entry]); }
	let next = select(best + 1u, 0u, best + 1u == count);
	let edge = mix(channels(p.stride + 8u * best + 4u), channels(p.stride + 8u * next + 4u), select(0.0, share.y / sum, sum > 0.0));
	return floor(mix(edge, channels(p.stride + 8u * count), number(entry)) + 0.5);
}

// A colour that is stored as the numbers A, R, G and B.
fn channels(at: u32) -> vec4<f32> { return vec4<f32>(pair(at + 1u), number(at + 3u), number(at)); }

// CanvasSpread: 0 stops at the ends, 1 repeats, 2 goes back and forth.
fn spread(t: f32, how: u32) -> f32 {
	if (how == 1u) { return t - floor(t); }
	if (how == 2u) { return 1.0 - abs(fract(t * 0.5) * 2.0 - 1.0); }
	return clamp(t, 0.0, 1.0);
}

fn entry(p: Paint, t: f32) -> vec4<f32> {
	return unpack(data[p.offset + u32(clamp(round(spread(t, p.stride) * f32(p.a.x)), 0.0, f32(p.a.x)))]);
}

fn mapped(p: Paint, x: vec2<i32>) -> vec2<f32> {
	let d = vec2<f32>(x - p.anchor);
	return p.fraction + vec2<f32>(d.x * p.matrix.x + d.y * p.matrix.z, d.x * p.matrix.y + d.y * p.matrix.w);
}

fn circle(p: Paint, x: vec2<i32>) -> vec4<f32> {
	let d = mapped(p, x) - p.scale;
	let l = length(d);
	if (l == 0.0) { return entry(p, 0.0); }
	let b = dot(p.scale, d / l);
	let k = b * b - (dot(p.scale, p.scale) - 1.0);
	if (k < 0.0) { return entry(p, 1.0); }
	let s = sqrt(k) - b;
	if (s <= 0.0) { return entry(p, 1.0); }
	return entry(p, l / s);
}

// A texel of a tile; outside that of the next tile or the one at the edge.
fn wrapped(i: i32, size: i32, how: u32) -> i32 {
	if (how == 1u) { return ((i % size) + size) % size; }
	if (how == 2u && i < 0) { return clamp(-i - 1, 0, size - 1); }
	if (how == 2u && i >= size) { return clamp(2 * size - 1 - i, 0, size - 1); }
	return clamp(i, 0, size - 1);
}

fn tileTexel(p: Paint, t: vec2<i32>) -> vec4<f32> {
	let how = select(vec2<u32>(0u), vec2<u32>(u32(p.a.z) & 3u, (u32(p.a.z) >> 2u) & 3u), (p.a.z & 32) != 0);
	let at = vec2<i32>(wrapped(t.x, p.a.x, how.x), wrapped(t.y, p.a.y, how.y));
	let pixels = data[p.offset + 5u];
	if (pixels == 0xffffffffu) { return floor(textureLoad(image, at, 0) * 255.0 + 0.5); }
	return unpack(data[pixels + u32(at.y * p.a.x + at.x)]);
}

fn tile(p: Paint, x: vec2<i32>) -> vec4<f32> {
	var u = mapped(p, x);
	let how = vec2<u32>(u32(p.a.z) & 3u, (u32(p.a.z) >> 2u) & 3u);
	if (how.x != 0u) { u.x = spread(u.x, how.x); }
	if (how.y != 0u) { u.y = spread(u.y, how.y); }
	let t = u * vec2<f32>(number(p.offset), number(p.offset + 1u)) + vec2<f32>(number(p.offset + 2u), number(p.offset + 3u));
	if ((p.a.z & 16) != 0 && (any(t < vec2<f32>(0.0)) || any(t >= vec2<f32>(p.a.xy)))) { return vec4<f32>(0.0); }
	let opacity = number(p.offset + 4u);
	// A sample on the edge of a texel is the texel after it, whatever the rounding.
	if ((p.a.z & 64) != 0) { return floor(tileTexel(p, vec2<i32>(floor(t + 0.002))) * opacity + 0.5); }
	let s = t - 0.5;
	let base = floor(s);
	let at = vec2<i32>(base);
	let f = s - base;
	let top = mix(tileTexel(p, at), tileTexel(p, at + vec2<i32>(1, 0)), f.x);
	let bottom = mix(tileTexel(p, at + vec2<i32>(0, 1)), tileTexel(p, at + vec2<i32>(1, 1)), f.x);
	return floor(mix(top, bottom, f.y) * opacity + 0.5);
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
		case LINE: { return entry(p, mapped(p, x).x); }
		case COPY: { return unpack(data[p.offset + u32(x.y - p.anchor.y) * p.stride + u32(x.x - p.anchor.x)]); }
		case HATCH: { return unpack(data[p.offset + u32(((x.y - p.anchor.y) & 7) * 8 + ((x.x - p.anchor.x) & 7))]); }
		case COPY_PICTURE: { return textureLoad(image, x - p.anchor, 0) * 255.0; }
		case SCALE_PICTURE: {
			let c = textureLoad(image, x - p.anchor, 0) * 255.0;
			return floor(select(c, c.wwww, p.stride == 1u) * p.matrix + 0.5);
		}
		case TINT: { return floor(unpack(p.color) * (unpack(data[p.offset + u32(x.y - p.anchor.y) * p.stride + u32(x.x - p.anchor.x)]).w / 255.0) + 0.5); }
		default: { return unpack(p.color); }
	}
}

fn color(p: Paint, x: vec2<i32>) -> vec4<f32> {
	if (p.kind == SAMPLE || p.kind == SAMPLE_PICTURE) { return sample(p, x); }
	if (p.kind == TILE) { return tile(p, x); }
	if (p.kind == CIRCLE) { return circle(p, x); }
	if (p.kind == FAN) { return fan(p, x); }
	return plain(p, x);
}

fn scaled(c: vec4<f32>, coverage: f32) -> vec4<f32> {
	return floor(c * coverage / 255.0 + 0.5) / 255.0;
}

@fragment
fn fsBlend(v: Varying) -> @location(0) vec4<f32> {
	let coverage = coverageAt(v);
	if (coverage == 0.0) { discard; }
	return scaled(color(paintOf(v), vec2<i32>(v.position.xy)), coverage);
}

// One colour: most shapes of an application window. A rectangle with one coverage has nothing left to calculate.
struct SolidVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) color: vec4<f32>,
	@location(1) @interpolate(flat) place: vec4<u32>,      // The origin, the width and the coverage of the instance.
}

@vertex
fn vsSolid(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> SolidVarying {
	let i = instances[index];
	let origin = vec2<u32>(i.xy & 0xffffu, i.xy >> 16u);
	let width = i.wh & 0xffffu;
	let at = place(i, corner);
	var v: SolidVarying;
	v.position = vec4<f32>(at.x / globals.size.x * 2.0 - 1.0, 1.0 - at.y / globals.size.y * 2.0, 0.0, 1.0);
	v.color = unpack(paints[i.paint].color);
	if ((i.coverage & CONSTANT) != 0u) { v.color = scaled(v.color, f32(i.coverage & 0xffu)); }
	v.place = vec4<u32>(origin, width, i.coverage);
	return v;
}

@fragment
fn fsSolid(v: SolidVarying) -> @location(0) vec4<f32> {
	if ((v.place.w & CONSTANT) != 0u) { return v.color; }
	let at = vec2<u32>(v.position.xy) - v.place.xy;
	let o = v.place.w + at.y * v.place.z + at.x;
	return scaled(v.color, f32((data[o >> 2u] >> ((o & 3u) * 8u)) & 0xffu));
}

@fragment
fn fsFlat(v: SolidVarying) -> @location(0) vec4<f32> { return v.color; }

// Large rectangles: most of the pixels of a picture, with a short program.
@fragment
fn fsPlain(v: Varying) -> @location(0) vec4<f32> {
	return scaled(plain(paintOf(v), vec2<i32>(v.position.xy)), f32(v.coverage & 0xffu));
}

// Those of them that hide what is under them.
@fragment
fn fsCover(v: Varying) -> @location(0) vec4<f32> {
	return plain(paintOf(v), vec2<i32>(v.position.xy)) / 255.0;
}

// Gradients with one coverage: many pictures have one behind everything.
struct RampVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) transform: vec4<f32>,
	@location(1) @interpolate(flat) center: vec2<f32>,
	@location(2) @interpolate(flat) table: vec2<u32>,      // Its offset in data, and the bits of a phase below it.
	@location(3) @interpolate(flat) phase: vec3<u32>,
	@location(4) @interpolate(flat) coverage: f32,
}

@vertex
fn vsRamp(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> RampVarying {
	let i = instances[index];
	let p = paints[i.paint];
	let at = place(i, corner);
	var v: RampVarying;
	v.position = vec4<f32>(at.x / globals.size.x * 2.0 - 1.0, 1.0 - at.y / globals.size.y * 2.0, 0.0, 1.0);
	v.transform = p.matrix;
	v.center = vec2<f32>(p.anchor) + p.fraction;
	v.table = vec2<u32>(p.offset, p.stride);
	v.phase = vec3<u32>(p.a.xyz);
	v.coverage = f32(i.coverage & 0xffu) / 255.0;
	return v;
}

// gradient() and radial(), the latter without a focus.
fn gradientAt(v: RampVarying) -> vec4<f32> {
	let x = vec2<u32>(v.position.xy);
	return unpack4x8unorm(data[v.table.x + ((v.phase.x + x.x * v.phase.y + x.y * v.phase.z) >> v.table.y)]).zyxw * v.coverage;
}

@fragment
fn fsGradient(v: RampVarying) -> @location(0) vec4<f32> { return gradientAt(v); }

fn radialAt(v: RampVarying) -> vec4<f32> {
	let d = v.position.xy - v.center;
	let r = length(vec2<f32>(d.x * v.transform.x + d.y * v.transform.z, d.x * v.transform.y + d.y * v.transform.w));
	return unpack4x8unorm(data[v.table.x + u32((1.0 - min(r, 1.0)) * 1024.0 + 0.5)]).zyxw * select(0.0, v.coverage, r <= 1.0);
}

@fragment
fn fsRadial(v: RampVarying) -> @location(0) vec4<f32> { return radialAt(v); }

// The same with one change of colour: a background has millions of pixels, and a table takes longer than the arithmetic.
struct SlopeVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) at: vec2<f32>,                            // The pixel in the circle.
	@location(1) @interpolate(flat) first: vec4<f32>,
	@location(2) @interpolate(flat) change: vec4<f32>,
	@location(3) @interpolate(flat) slope: vec2<f32>,
}

@vertex
fn vsRadialSlope(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> SlopeVarying {
	let i = instances[index];
	let p = paints[i.paint];
	let at = place(i, corner);
	let d = at - vec2<f32>(p.anchor) - p.fraction;
	let coverage = f32(i.coverage & 0xffu) / 255.0;
	var v: SlopeVarying;
	v.position = vec4<f32>(at.x / globals.size.x * 2.0 - 1.0, 1.0 - at.y / globals.size.y * 2.0, 0.0, 1.0);
	v.at = vec2<f32>(d.x * p.matrix.x + d.y * p.matrix.z, d.x * p.matrix.y + d.y * p.matrix.w);
	v.first = unpack4x8unorm(p.color).zyxw * coverage;
	v.change = unpack4x8unorm(bitcast<u32>(p.whole.x)).zyxw * coverage - v.first;
	v.slope = vec2<f32>(bitcast<f32>(p.a.x), bitcast<f32>(p.a.y));
	return v;
}

@fragment
fn fsRadialSlope(v: SlopeVarying) -> @location(0) vec4<f32> {
	let r = length(v.at);
	return (v.first + v.change * clamp(r * v.slope.x + v.slope.y, 0.0, 1.0)) * step(r, 1.0);
}

// The texture of another picture that is enlarged, turned or moved, with the filter of the GPU. The texels outside the
// image are transparent: what the filter takes from them is the rest of the weight. No pixel takes a longer way than the
// others.
struct ImageVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) transform: vec4<f32>,
	@location(1) @interpolate(flat) start: vec4<f32>,      // The texel of the pixel (0, 0), and the size of the image.
	@location(2) @interpolate(flat) origin: vec4<f32>,     // The image in the texture, and the size of a texel.
	@location(3) @interpolate(flat) amount: vec2<f32>,     // The coverage, and the least alpha.
}

@vertex
fn vsImage(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> ImageVarying {
	let i = instances[index];
	let p = paints[i.paint];
	let at = place(i, corner);
	let d = vec2<f32>(p.anchor) + 0.5;
	var v: ImageVarying;
	v.position = vec4<f32>(at.x / globals.size.x * 2.0 - 1.0, 1.0 - at.y / globals.size.y * 2.0, 0.0, 1.0);
	v.transform = p.matrix;
	v.start = vec4<f32>(vec2<f32>(p.whole) + (p.fraction - vec2<f32>(d.x * p.matrix.x + d.y * p.matrix.z, d.x * p.matrix.y + d.y * p.matrix.w)), vec2<f32>(p.a.xy));
	v.origin = vec4<f32>(vec2<f32>(vec2<u32>(p.offset, p.stride)) + 0.5, 1.0 / vec2<f32>(vec2<u32>(p.color & 0xffffu, p.color >> 16u)));
	v.amount = vec2<f32>(f32(i.coverage & 0xffu) / 255.0, select(0.0, 1.0, globals.opaque != 0u && p.a.w == 1));
	return v;
}

fn texelAt(v: ImageVarying) -> vec2<f32> {
	return v.start.xy + vec2<f32>(v.position.x * v.transform.x + v.position.y * v.transform.z, v.position.x * v.transform.y + v.position.y * v.transform.w);
}

fn texelsAt(v: ImageVarying, t: vec2<f32>) -> vec4<f32> { return textureSampleLevel(image, linearly, (t + v.origin.xy) * v.origin.zw, 0.0); }

@fragment
fn fsLinear(v: ImageVarying) -> @location(0) vec4<f32> {
	let t = texelAt(v);
	let inside = clamp(t + 1.0, vec2<f32>(0.0), vec2<f32>(1.0)) * clamp(v.start.zw - t, vec2<f32>(0.0), vec2<f32>(1.0));
	let c = texelsAt(v, clamp(t, vec2<f32>(0.0), v.start.zw - 1.0)) * (inside.x * inside.y * v.amount.x);
	return vec4<f32>(c.xyz, max(c.w, v.amount.y));
}

// A weight, when its texel is one of the image.
fn within(w: vec2<f32>, i: vec2<f32>, size: vec2<f32>) -> vec2<f32> {
	return select(vec2<f32>(0.0), w, (i >= vec2<f32>(0.0)) & (i < size));
}

// Four by four texels: the two in the middle of a row or column are one read between them.
@fragment
fn fsCubic(v: ImageVarying) -> @location(0) vec4<f32> {
	let t = texelAt(v);
	let b = floor(t);
	let f = t - b;
	let size = v.start.zw;
	let w0 = within(f * (-0.5 + f * (1.0 - 0.5 * f)), b - 1.0, size);
	let w1 = within(1.0 + f * f * (1.5 * f - 2.5), b, size);
	let w2 = within(f * (0.5 + f * (2.0 - 1.5 * f)), b + 1.0, size);
	let w3 = within(f * f * (0.5 * f - 0.5), b + 2.0, size);
	let w = w1 + w2;
	let m = b + w2 / max(w, vec2<f32>(1e-6));
	let l = b - 1.0;
	let h = b + 2.0;
	let sum = (texelsAt(v, l) * w0.x + texelsAt(v, vec2<f32>(m.x, l.y)) * w.x + texelsAt(v, vec2<f32>(h.x, l.y)) * w3.x) * w0.y
		+ (texelsAt(v, vec2<f32>(l.x, m.y)) * w0.x + texelsAt(v, m) * w.x + texelsAt(v, vec2<f32>(h.x, m.y)) * w3.x) * w.y
		+ (texelsAt(v, vec2<f32>(l.x, h.y)) * w0.x + texelsAt(v, vec2<f32>(m.x, h.y)) * w.x + texelsAt(v, h) * w3.x) * w3.y;
	let a = clamp(sum.w, 0.0, 1.0);
	return vec4<f32>(clamp(sum.xyz, vec3<f32>(0.0), vec3<f32>(a)) * v.amount.x, max(a * v.amount.x, v.amount.y));
}

// Another picture, pixel for pixel: as it is, times a colour, or its alpha times one. Layers are large.
struct PictureVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) factors: vec4<f32>,
	@location(1) @interpolate(flat) anchor: vec3<i32>,     // The pixel (0, 0), and 1 for the alpha.
	@location(2) @interpolate(flat) coverage: f32,
}

@vertex
fn vsPicture(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> PictureVarying {
	let i = instances[index];
	let p = paints[i.paint];
	let at = place(i, corner);
	let scales = p.kind == SCALE_PICTURE;
	var v: PictureVarying;
	v.position = vec4<f32>(at.x / globals.size.x * 2.0 - 1.0, 1.0 - at.y / globals.size.y * 2.0, 0.0, 1.0);
	v.factors = select(vec4<f32>(1.0), p.matrix, scales) * 255.0;
	v.anchor = vec3<i32>(p.anchor, select(0, 1, scales && p.stride == 1u));
	v.coverage = f32(i.coverage & 0xffu) / 255.0;
	return v;
}

@fragment
fn fsPicture(v: PictureVarying) -> @location(0) vec4<f32> {
	let c = textureLoad(image, vec2<i32>(v.position.xy) - v.anchor.xy, 0);
	let scaled = floor(select(c, c.wwww, v.anchor.z != 0) * v.factors + 0.5);
	return select(floor(scaled * v.coverage + 0.5), scaled, v.coverage == 1.0) / 255.0;
}

@fragment
fn fsReplace(v: Varying) -> @location(0) vec4<f32> {
	let c = color(paintOf(v), vec2<i32>(v.position.xy)) / 255.0;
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

// The blur of a box with round corners: exact along one axis, summed up along the other.
fn softCoverage(at: vec2<f32>, box: vec2<f32>, radii: vec2<f32>, sigma: f32) -> f32 {
	var p = at;
	var h = box;
	var r = radii;
	if (h.x <= 0.0 || h.y <= 0.0) { return 0.0; }
	// Without a round corner in reach the blurs along x and y are apart.
	if (r.x <= 0.0 || r.y <= 0.0 || any(abs(p) + 3.0 * sigma <= h - r)) { return softSpan(p.x, h.x, sigma) * softSpan(p.y, h.y, sigma); }
	// What round corners that are small for the blur take away blurs like their area at its centre. Measured against the
	// integral it is off by less than a level (of 255), as the sum below.
	if (max(r.x, r.y) <= select(1.0, 1.75, all(r < h)) * sigma) {
		let wide = sigma * sigma + 0.035159 * r * r;
		let middle = h - 0.223368 * r;
		let near = p - middle;
		let far = p + middle;
		let g = exp(vec4<f32>(near * near, far * far) * (-0.5 / wide).xyxy);
		let corners = 0.0341549 * r.x * r.y / sqrt(wide.x * wide.y) * (g.x + g.z) * (g.y + g.w);
		return max(softSpan(p.x, h.x, sigma) * softSpan(p.y, h.y, sigma) - corners, 0.0);
	}
	// Nor is there anything to sum up away from the edge, which is at least this far from a pixel by a corner.
	let q = abs(p) - h + r;
	if (q.x > 0.0 && q.y > 0.0) {
		let away = (length(q / r) - 1.0) * min(r.x, r.y);
		if (away > 3.5 * sigma) { return 0.0; }
		if (away < -3.5 * sigma && all(h == r)) { return 1.0; }
	}
	// The steps go along the edge rather than across it, where the lines through the shape change their length at once. In
	// a flat shape they go along it: both edges are in reach.
	let least = min(h.x, h.y);
	let most = max(h.x, h.y);
	if (select(q.y * r.x * r.x > q.x * r.y * r.y, h.x > h.y, most > 3.0 * least && least < 6.0 * sigma)) {
		p = p.yx;
		h = h.yx;
		r = r.yx;
	}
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
	// What is beyond three deviations is missing.
	return min(sum * step * 0.40001942 / sigma, 1.0);
}

fn number(at: u32) -> f32 { return bitcast<f32>(data[at]); }
fn pair(at: u32) -> vec2<f32> { return vec2<f32>(number(at), number(at + 1u)); }

// GpuShape: the coverage from 0 to 1.
fn shapeCoverage(v: SolidShapeVarying) -> f32 {
	let x = v.position.xy;
	let scale = bitcast<f32>(v.kind.z);
	if (v.kind.x == 2u) {
		return textureSampleLevel(softened, linearly, (x * scale + v.center.xy) / vec2<f32>(textureDimensions(softened)), 0.0).r;
	}
	let d = x - v.center.xy;
	if (v.kind.x == 1u) {
		let t = min(length(d) * scale, 255.0);
		let i = u32(min(t, 254.0));
		let table = v.kind.y + i;
		return mix(number(table), number(table + 1u), t - f32(i));
	}
	let axis = v.center.zw;
	let p = vec2<f32>(dot(d, axis), d.y * axis.x - d.x * axis.y);
	let halfSize = v.halfSize.xy;
	let radii = v.halfSize.zw;
	let line = v.hole.z;
	let sigma = v.hole.w;
	if (sigma > 0.0) {
		var c = softCoverage(p, halfSize, radii, sigma);
		if (line > 0.0) { c -= softCoverage(p, halfSize - line, v.hole.xy, sigma); }
		return max(c, 0.0);
	}
	var c = roundCoverage(p, halfSize, radii);
	if (line > 0.0) { c -= roundCoverage(p, halfSize - line, v.hole.xy); }
	return max(c, 0.0);
}

@fragment
fn fsShape(v: ShapeVarying) -> @location(0) vec4<f32> {
	let coverage = shapeCoverage(SolidShapeVarying(v.position, v.center, v.halfSize, v.hole, v.kind, vec4<f32>(0.0)));
	if (coverage <= 0.0) { discard; }
	let p = Paint(v.head.x, v.head.y, v.head.z, v.head.w, v.a, v.whole.xy, v.fraction.xy, v.transform, v.whole.zw, v.fraction.zw);
	return scaled(color(p, vec2<i32>(v.position.xy)), coverage * 255.0);
}

@fragment
fn fsSolidShape(v: SolidShapeVarying) -> @location(0) vec4<f32> {
	let coverage = shapeCoverage(v);
	if (coverage <= 0.0) { discard; }
	return scaled(v.color, coverage * 255.0);
}

// A segment of a stroked line. The coverage of a pixel is that of the nearest segment: no pixel is blended twice where
// two of them meet.
struct StrokeVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) ends: vec4<f32>,       // The segment,
	@location(1) @interpolate(flat) beside: vec4<f32>,     // the points before and after it, or its own at the end of a line,
	@location(2) @interpolate(flat) limit: vec4<f32>,      // the pixels it may change,
	@location(3) @interpolate(flat) style: vec4<f32>,      // half the width, the length of the caps, 1 for round ones, 1 for mitered joins,
	@location(4) @interpolate(flat) color: vec4<f32>,
	@location(5) @interpolate(flat) closing: u32,          // and whether a closed line starts (1) or ends (2) with it.
}

// How far the join of two directions reaches beyond the point they meet in: to the tip of a miter or the end of its side.
fn joinReach(u: vec2<f32>, v: vec2<f32>, style: vec4<f32>) -> f32 {
	let c = dot(u, v) / max(length(u) * length(v), 1e-12);
	return style.x * select(1.0, max(sqrt(max(1.0 - c, 0.0) / max(1.0 + c, 1e-3)), sqrt(max(1.0 - c * c, 0.0))), style.w == 1.0);
}

@vertex
fn vsStroke(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> StrokeVarying {
	let i = instances[index];
	let p = paints[i.paint];
	let at = i.coverage & 0x0fffffffu;
	let a = pair(at + 2u);
	let b = pair(at + 4u);
	let u = normalize(b - a);
	let low = vec2<f32>(vec2<u32>(i.xy & 0xffffu, i.xy >> 16u));
	var v: StrokeVarying;
	v.ends = vec4<f32>(a, b);
	v.beside = vec4<f32>(pair(at), pair(at + 6u));
	v.limit = vec4<f32>(low, low + vec2<f32>(vec2<u32>(i.wh & 0xffffu, i.wh >> 16u)));
	v.style = p.matrix;
	v.color = unpack(p.color);
	v.closing = (i.coverage >> 28u) & 3u;
	// The segment before it draws the join at its start.
	var before = v.style.y;
	if (any(v.beside.xy != a)) { before = select(0.1, joinReach(a - v.beside.xy, u, v.style), v.closing == 1u); }
	var after = v.style.y;
	if (any(v.beside.zw != b)) { after = joinReach(u, v.beside.zw - b, v.style); }
	let wide = vec2<f32>(-u.y, u.x) * (v.style.x + 0.75) * (f32(corner & 1u) * 2.0 - 1.0);
	let place = select(a - u * (before + 0.75), b + u * (after + 0.75), (corner >> 1u) == 1u) + wide;
	v.position = vec4<f32>(place.x / globals.size.x * 2.0 - 1.0, 1.0 - place.y / globals.size.y * 2.0, 0.0, 1.0);
	return v;
}

// The area of a pixel on one side of a line, from the distance of its centre and the direction across the line.
fn halfArea(s: f32, n: vec2<f32>) -> f32 {
	let a = max(abs(n.x), abs(n.y));
	let b = min(abs(n.x), abs(n.y));
	if (abs(s) <= 0.5 * (a - b)) { return 0.5 + s / a; }
	let v = max(0.5 * (a + b) - abs(s), 0.0);
	let rest = v * v / max(2.0 * a * b, 1e-9);
	return select(rest, 1.0 - rest, s > 0.0);
}

fn bandArea(s: f32, n: vec2<f32>, r: f32) -> f32 { return halfArea(r - s, n) - halfArea(-r - s, n); }

fn segmentDistance(p: vec2<f32>, a: vec2<f32>, b: vec2<f32>) -> f32 {
	let d = b - a;
	return length(p - a - d * clamp(dot(p - a, d) / dot(d, d), 0.0, 1.0));
}

// A pixel beyond the end of a segment, where another one starts or ends.
fn joinArea(p: vec2<f32>, at: vec2<f32>, other: vec2<f32>, own: f32, v: StrokeVarying) -> f32 {
	let r = v.style.x;
	if (v.style.w == 1.0) {
		let u = normalize(other - at);
		let n = vec2<f32>(-u.y, u.x);
		let side = bandArea(dot(p - at, n), n, r);
		// What both have of the pixel: of sides in the same direction the smaller part, of opposite ones what is over all of it.
		let same = dot(normalize(at - select(v.ends.xy, v.ends.zw, all(at == v.ends.xy))), u);
		return mix(own * side, select(max(own + side - 1.0, 0.0), min(own, side), same > 0.0), abs(same));
	}
	let l = length(p - at);
	return bandArea(l, (p - at) / max(l, 1e-6), r);
}

fn capArea(beyond: f32, across: f32, n: vec2<f32>, u: vec2<f32>, own: f32, style: vec4<f32>) -> f32 {
	let r = style.x;
	if (style.z == 1.0 && r >= 1.0) {
		if (beyond <= 0.0) { return own; }
		let d = u * beyond + n * across;
		let l = length(d);
		return bandArea(l, d / max(l, 1e-6), r);
	}
	// A round cap smaller than a pixel covers its area.
	return own * clamp(0.5 + select(style.y, 0.7854 * r, style.z == 1.0) - beyond, 0.0, 1.0);
}

@fragment
fn fsStroke(v: StrokeVarying) -> @location(0) vec4<f32> {
	let p = v.position.xy;
	if (any(p < v.limit.xy) || any(p > v.limit.zw)) { discard; }
	let a = v.ends.xy;
	let b = v.ends.zw;
	let size = length(b - a);
	let u = (b - a) / size;
	let n = vec2<f32>(-u.y, u.x);
	let along = dot(p - a, u);
	let across = dot(p - a, n);
	let own = segmentDistance(p, a, b);
	// Where two are as near, the first one draws: with some room, so that rounding leaves no pixel to neither.
	const LATER = 0.001;
	const EARLIER = 0.002;
	let joinsBefore = any(v.beside.xy != a);
	let joinsAfter = any(v.beside.zw != b);
	if (joinsBefore && own - segmentDistance(p, v.beside.xy, a) >= select(-LATER, EARLIER, v.closing == 1u)) { discard; }
	if (joinsAfter && own - segmentDistance(p, b, v.beside.zw) >= select(EARLIER, -LATER, v.closing == 2u)) { discard; }
	let line = bandArea(across, n, v.style.x);
	var c = line;
	if (joinsBefore) {
		if (along < 0.0) { c = joinArea(p, a, v.beside.xy, line, v); }
	} else {
		c = min(c, capArea(-along, across, n, -u, line, v.style));
	}
	if (joinsAfter) {
		if (along > size) { c = joinArea(p, b, v.beside.zw, line, v); }
	} else {
		c = min(c, capArea(along - size, across, n, u, line, v.style));
	}
	if (c <= 0.0) { discard; }
	return scaled(v.color, c * 255.0);
}

// Shapes with a gradient.
struct RampShapeVarying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) center: vec4<f32>,
	@location(1) @interpolate(flat) halfSize: vec4<f32>,
	@location(2) @interpolate(flat) hole: vec4<f32>,
	@location(3) @interpolate(flat) kind: vec4<u32>,
	@location(4) @interpolate(flat) transform: vec4<f32>,
	@location(5) @interpolate(flat) middle: vec2<f32>,
	@location(6) @interpolate(flat) table: vec2<u32>,
	@location(7) @interpolate(flat) phase: vec3<u32>,
}

@vertex
fn vsRampShape(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> RampShapeVarying {
	let s = shapeOf(index, corner);
	let p = paints[instances[index].paint];
	return RampShapeVarying(s.position, s.center, s.halfSize, s.hole, s.kind, p.matrix, vec2<f32>(p.anchor) + p.fraction, vec2<u32>(p.offset, p.stride), vec3<u32>(p.a.xyz));
}

fn rampShapeCoverage(v: RampShapeVarying) -> f32 { return shapeCoverage(SolidShapeVarying(v.position, v.center, v.halfSize, v.hole, v.kind, vec4<f32>(0.0))); }

@fragment
fn fsGradientShape(v: RampShapeVarying) -> @location(0) vec4<f32> {
	return gradientAt(RampVarying(v.position, v.transform, v.middle, v.table, v.phase, rampShapeCoverage(v)));
}

@fragment
fn fsRadialShape(v: RampShapeVarying) -> @location(0) vec4<f32> {
	return radialAt(RampVarying(v.position, v.transform, v.middle, v.table, v.phase, rampShapeCoverage(v)));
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
	let p = paintOf(v);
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
