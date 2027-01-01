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

// The step: reading it from the buffer for every pixel takes longer.
struct Varying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) place: vec4<i32>,
	@location(1) @interpolate(flat) area: vec4<i32>,
	@location(2) @interpolate(flat) numbers: vec4<i32>,    // Their first one, the count, the padding and the flags.
	@location(3) @interpolate(flat) scale: vec4<f32>,      // And the taps.
	@location(4) @interpolate(flat) tint: vec4<f32>,
}

@vertex
fn vs(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> Varying {
	let s = steps[index];
	let at = vec2<f32>(s.place.xy + s.place.zw * vec2<i32>(i32(corner & 1u), i32(corner >> 1u)));
	var v: Varying;
	v.position = vec4<f32>(at.x / s.size.x * 2.0 - 1.0, 1.0 - at.y / s.size.y * 2.0, 0.0, 1.0);
	v.place = s.place;
	v.area = s.area;
	v.numbers = vec4<i32>(s.first, s.count, s.padding, i32(s.flags));
	v.scale = vec4<f32>(s.scale, vec2<f32>(s.taps));
	v.tint = s.tint;
	return v;
}

// The columns of a reduced image, then its rows (ImageSampler.BuildTaps). The numbers are the first texel of every row (or
// column), then the distances from it and the weights: two texels are one read between them.
fn reduced(v: Varying, along: i32, at: vec2<f32>, axis: vec2<f32>, rows: i32) -> vec4<f32> {
	let one = 1.0 / vec2<f32>(textureDimensions(image));
	let start = at + axis * numbers[v.numbers.x + along] + 0.5;
	var next = v.numbers.x + rows + along * v.numbers.y * 2;
	let end = next + v.numbers.y * 2;
	var sum = vec4<f32>(0.0);
	for (; next < end; next += 2) { sum += textureSampleLevel(image, linearly, (start + axis * numbers[next]) * one, 0.0) * numbers[next + 1]; }
	return sum;
}

@fragment
fn fsColumns(v: Varying) -> @location(0) vec4<f32> {
	let x = vec2<i32>(v.position.xy) - v.place.xy;
	return reduced(v, x.y, vec2<f32>(v.area.xy + vec2<i32>(x.x, 0)), vec2<f32>(0.0, 1.0), v.place.w);
}

@fragment
fn fsRows(v: Varying) -> @location(0) vec4<f32> {
	let x = vec2<i32>(v.position.xy) - v.place.xy;
	let sum = reduced(v, x.x, vec2<f32>(v.area.xy + vec2<i32>(0, x.y)), vec2<f32>(1.0, 0.0), v.place.z);
	let a = floor(clamp(sum.w, 0.0, 1.0) * 255.0 + 0.5) / 255.0;
	return vec4<f32>(floor(clamp(sum.xyz, vec3<f32>(0.0), vec3<f32>(a)) * 255.0 + 0.5) / 255.0, a);
}

// The sum of the pixels of a texel, divided by the number of a whole one: every read is the mean of two by two. The texels
// outside the area are the pixels at its edges.
@fragment
fn fsReduce(v: Varying) -> @location(0) vec4<f32> {
	let first = (floor(v.position.xy) - f32(v.numbers.z)) * v.scale.xy;
	let pair = min(v.scale.xy, vec2<f32>(2.0));
	let one = 1.0 / vec2<f32>(textureDimensions(image));
	let size = vec2<f32>(v.area.zw);
	let taps = vec2<i32>(v.scale.zw);
	var sum = vec4<f32>(0.0);
	for (var j = 0; j < taps.y; j++) {
		for (var i = 0; i < taps.x; i++) {
			let at = first + vec2<f32>(vec2<i32>(i, j)) * pair;
			let part = select(clamp((size - at) / pair, vec2<f32>(0.0), vec2<f32>(1.0)), vec2<f32>(1.0), (first < vec2<f32>(0.0)) | (first >= size));
			sum += textureSampleLevel(image, linearly, (vec2<f32>(v.area.xy) + clamp(at + pair * 0.5, vec2<f32>(0.5), size - 0.5)) * one, 0.0) * part.x * part.y;
		}
	}
	return sum / (v.scale.z * v.scale.w);
}

// The weights are the same on both sides, and two texels are one read between them: the numbers are the weight of the
// texel itself, then the distance and the weight of every pair. The edges reach some texels: those have weights of their
// own (BlurWeights).
fn spread(v: Varying, axis: vec2<i32>) -> vec4<f32> {
	let pixel = vec2<i32>(v.position.xy);
	let x = pixel.x * axis.x + pixel.y * axis.y - v.numbers.z;
	var sum = vec4<f32>(0.0);
	if (x < v.area.x || x >= v.area.y) {
		let last = x >= v.area.y;
		let start = select(-v.numbers.z, i32(v.scale.z) + v.numbers.z - v.area.z, last);
		let row = select(x + v.numbers.z, x - v.area.y + v.area.x + v.numbers.z, last);
		let weights = v.area.w + row * v.area.z;
		let origin = pixel + axis * (start - x);
		for (var i = 0; i < v.area.z; i++) { sum += textureLoad(image, origin + axis * i, 0) * numbers[weights + i]; }
		return sum;
	}
	let one = 1.0 / vec2<f32>(textureDimensions(image));
	sum = textureLoad(image, pixel, 0) * numbers[v.numbers.x];
	for (var i = 0; i < v.numbers.y; i++) {
		let d = vec2<f32>(axis) * numbers[v.numbers.x + 1 + 2 * i];
		sum += (textureSampleLevel(image, linearly, (v.position.xy - d) * one, 0.0) + textureSampleLevel(image, linearly, (v.position.xy + d) * one, 0.0)) * numbers[v.numbers.x + 2 + 2 * i];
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
	let at = (v.position.xy - vec2<f32>(v.place.xy)) / v.scale.xy + f32(v.numbers.z);
	var c = textureSampleLevel(image, linearly, at / vec2<f32>(textureDimensions(image)), 0.0);
	if ((u32(v.numbers.w) & TINT) != 0u) { c = v.tint * c.w; }
	c = floor(clamp(c, vec4<f32>(0.0), c.wwww) * 255.0 + 0.5) / 255.0;
	return vec4<f32>(c.xyz, select(c.w, 1.0, (u32(v.numbers.w) & OPAQUE) != 0u));
}
