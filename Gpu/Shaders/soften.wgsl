// Blurs the coverages of a picture into one texture: they are reduced, then blurred along x, then along y.
struct Blur {
	place: vec2<u32>, size: vec2<u32>,        // The texels of the result.
	offset: u32, width: i32, height: i32,     // The coverage in data, in bytes,
	reduction: i32,                           // and its pixels per texel.
	origin: vec2<i32>,                        // The first pixel of the result in the coverage.
	deviation: f32,                           // In texels.
	texture: u32,                             // Of the first blur: the size of the texture, 16 bits each.
}

@group(0) @binding(0) var<storage, read> blurs: array<Blur>;
@group(0) @binding(1) var<storage, read> data: array<u32>;
@group(0) @binding(2) var image: texture_2d<f32>;
@group(0) @binding(3) var linearly: sampler;

struct Varying {
	@builtin(position) position: vec4<f32>,
	@location(0) @interpolate(flat) index: u32,
}

@vertex
fn vs(@builtin(vertex_index) corner: u32, @builtin(instance_index) index: u32) -> Varying {
	let b = blurs[index];
	let at = vec2<f32>(b.place + b.size * vec2<u32>(corner & 1u, corner >> 1u));
	let size = vec2<f32>(vec2<u32>(blurs[0].texture & 0xffffu, blurs[0].texture >> 16u));
	var v: Varying;
	v.position = vec4<f32>(at.x / size.x * 2.0 - 1.0, 1.0 - at.y / size.y * 2.0, 0.0, 1.0);
	v.index = index;
	return v;
}

@fragment
fn fsReduce(v: Varying) -> @location(0) vec4<f32> {
	let b = blurs[v.index];
	let first = (vec2<i32>(v.position.xy) - vec2<i32>(b.place)) * b.reduction + b.origin;
	let low = max(first, vec2<i32>(0));
	let high = min(first + b.reduction, vec2<i32>(b.width, b.height));
	var sum = 0u;
	for (var y = low.y; y < high.y; y++) {
		for (var x = low.x; x < high.x; x++) {
			let o = b.offset + u32(y * b.width + x);
			sum += (data[o >> 2u] >> ((o & 3u) * 8u)) & 0xffu;
		}
	}
	return vec4<f32>(f32(sum) / (255.0 * f32(b.reduction * b.reduction)));
}

// Pairs of texels with one read between them.
fn soften(v: Varying, axis: vec2<f32>) -> vec4<f32> {
	let b = blurs[v.index];
	let size = vec2<f32>(textureDimensions(image));
	let low = vec2<f32>(b.place) - 0.5;
	let high = vec2<f32>(b.place + b.size) + 0.5;
	let f = -0.5 / (b.deviation * b.deviation);
	var sum = textureSampleLevel(image, linearly, v.position.xy / size, 0.0).r;
	var weight = 1.0;
	let reach = i32(ceil(3.0 * b.deviation));
	for (var i = 1; i <= reach; i += 2) {
		let near = exp(f * f32(i * i));
		let far = exp(f * f32((i + 1) * (i + 1)));
		let step = axis * (f32(i) + far / (near + far));
		// The texels around a result are zero, those behind them belong to another one.
		let before = clamp(v.position.xy - step, low, high);
		let after = clamp(v.position.xy + step, low, high);
		sum += (near + far) * (textureSampleLevel(image, linearly, before / size, 0.0).r + textureSampleLevel(image, linearly, after / size, 0.0).r);
		weight += 2.0 * (near + far);
	}
	return vec4<f32>(sum / weight);
}

@fragment
fn fsSoftenX(v: Varying) -> @location(0) vec4<f32> { return soften(v, vec2<f32>(1.0, 0.0)); }

@fragment
fn fsSoftenY(v: Varying) -> @location(0) vec4<f32> { return soften(v, vec2<f32>(0.0, 1.0)); }
