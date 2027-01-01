// Reduced images and blurs, which take several passes. Colours are premultiplied, from 0 to 1.
struct Step {
	place: vec4<i32>,       // The pixels of the target: the first ones, and their number.
	area: vec4<i32>,        // The pixels of the source, likewise. Of a blur: the texels before the plain ones, those until
	                        // the end of these, the weights of every other texel, and the first of these weights.
	size: vec2<f32>,        // The target.
	scale: vec2<f32>,       // The pixels per texel of a blur.
	taps: vec2<i32>,        // The reads per texel, or the number of texels.
	first: i32,             // The numbers of the pass: the weights, or before them the first texel of every row (or column).
	count: i32,             // The weights per pixel.
	flags: u32,
	padding: i32,           // The texels around those of the area.
	unused: vec2<i32>,
	tint: vec4<f32>,
}

const TINT = 1u;            // The alpha times a colour.
const OPAQUE = 2u;

@group(0) @binding(0) var<storage, read> steps: array<Step>;
@group(0) @binding(1) var<storage, read> numbers: array<f32>;
@group(0) @binding(2) var image: texture_2d<f32>;
@group(0) @binding(3) var linearly: sampler;

struct Varying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) index: u32,
}

@vertex
fn vs(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> Varying {
	let s = steps[index];
	let at = vec2<f32>(s.place.xy + s.place.zw * vec2<i32>(i32(corner & 1u), i32(corner >> 1u)));
	var v: Varying;
	v.position = vec4<f32>(at.x / s.size.x * 2.0 - 1.0, 1.0 - at.y / s.size.y * 2.0, 0.0, 1.0);
	v.index = index;
	return v;
}

// The columns of a reduced image, then its rows (ImageSampler.BuildTaps).
@fragment
fn fsColumns(v: Varying) -> @location(0) vec4<f32> {
	let s = steps[v.index];
	let x = vec2<i32>(v.position.xy) - s.place.xy;
	let origin = vec2<i32>(s.area.x + x.x, s.area.y + i32(numbers[s.first + x.y]));
	let weights = s.first + s.place.w + x.y * s.count;
	var sum = vec4<f32>(0.0);
	for (var i = 0; i < s.count; i++) { sum += textureLoad(image, origin + vec2<i32>(0, i), 0) * numbers[weights + i]; }
	return sum;
}

@fragment
fn fsRows(v: Varying) -> @location(0) vec4<f32> {
	let s = steps[v.index];
	let x = vec2<i32>(v.position.xy) - s.place.xy;
	let origin = vec2<i32>(s.area.x + i32(numbers[s.first + x.x]), s.area.y + x.y);
	let weights = s.first + s.place.z + x.x * s.count;
	var sum = vec4<f32>(0.0);
	for (var i = 0; i < s.count; i++) { sum += textureLoad(image, origin + vec2<i32>(i, 0), 0) * numbers[weights + i]; }
	let a = floor(clamp(sum.w, 0.0, 1.0) * 255.0 + 0.5) / 255.0;
	return vec4<f32>(floor(clamp(sum.xyz, vec3<f32>(0.0), vec3<f32>(a)) * 255.0 + 0.5) / 255.0, a);
}

// The sum of the pixels of a texel, divided by the number of a whole one: every read is the mean of two by two. The texels
// outside the area are the pixels at its edges.
@fragment
fn fsReduce(v: Varying) -> @location(0) vec4<f32> {
	let s = steps[v.index];
	let first = (floor(v.position.xy) - f32(s.padding)) * s.scale;
	let pair = min(s.scale, vec2<f32>(2.0));
	let one = 1.0 / vec2<f32>(textureDimensions(image));
	let size = vec2<f32>(s.area.zw);
	var sum = vec4<f32>(0.0);
	for (var j = 0; j < s.taps.y; j++) {
		for (var i = 0; i < s.taps.x; i++) {
			let at = first + vec2<f32>(vec2<i32>(i, j)) * pair;
			let part = select(clamp((size - at) / pair, vec2<f32>(0.0), vec2<f32>(1.0)), vec2<f32>(1.0), (first < vec2<f32>(0.0)) | (first >= size));
			sum += textureSampleLevel(image, linearly, (vec2<f32>(s.area.xy) + clamp(at + pair * 0.5, vec2<f32>(0.5), size - 0.5)) * one, 0.0) * part.x * part.y;
		}
	}
	return sum / f32(s.taps.x * s.taps.y);
}

// The weights are the same on both sides, and two texels are one read between them: the numbers are the weight of the
// texel itself, then the distance and the weight of every pair. The edges reach some texels: those have weights of their
// own (BlurWeights).
fn spread(v: Varying, axis: vec2<i32>) -> vec4<f32> {
	let s = steps[v.index];
	let pixel = vec2<i32>(v.position.xy);
	let x = pixel.x * axis.x + pixel.y * axis.y - s.padding;
	var sum = vec4<f32>(0.0);
	if (x < s.area.x || x >= s.area.y) {
		let last = x >= s.area.y;
		let start = select(-s.padding, s.taps.x + s.padding - s.area.z, last);
		let row = select(x + s.padding, x - s.area.y + s.area.x + s.padding, last);
		let weights = s.area.w + row * s.area.z;
		let origin = pixel + axis * (start - x);
		for (var i = 0; i < s.area.z; i++) { sum += textureLoad(image, origin + axis * i, 0) * numbers[weights + i]; }
		return sum;
	}
	let one = 1.0 / vec2<f32>(textureDimensions(image));
	sum = textureLoad(image, pixel, 0) * numbers[s.first];
	for (var i = 0; i < s.count; i++) {
		let d = vec2<f32>(axis) * numbers[s.first + 1 + 2 * i];
		sum += (textureSampleLevel(image, linearly, (v.position.xy - d) * one, 0.0) + textureSampleLevel(image, linearly, (v.position.xy + d) * one, 0.0)) * numbers[s.first + 2 + 2 * i];
	}
	return sum;
}

@fragment
fn fsSpreadX(v: Varying) -> @location(0) vec4<f32> { return spread(v, vec2<i32>(1, 0)); }

@fragment
fn fsSpreadY(v: Varying) -> @location(0) vec4<f32> { return spread(v, vec2<i32>(0, 1)); }

// The pixels between the texels.
@fragment
fn fsEnlarge(v: Varying) -> @location(0) vec4<f32> {
	let s = steps[v.index];
	let at = (v.position.xy - vec2<f32>(s.place.xy)) / s.scale + f32(s.padding);
	var c = textureSampleLevel(image, linearly, at / vec2<f32>(textureDimensions(image)), 0.0);
	if ((s.flags & TINT) != 0u) { c = s.tint * c.w; }
	c = floor(clamp(c, vec4<f32>(0.0), c.wwww) * 255.0 + 0.5) / 255.0;
	return vec4<f32>(c.xyz, select(c.w, 1.0, (s.flags & OPAQUE) != 0u));
}
