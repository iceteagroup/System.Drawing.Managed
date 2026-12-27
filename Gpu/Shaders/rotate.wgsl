// A rotated or skewed resampling, the kernel evaluated per pixel (ImageSampler.SampleKernel and SampleBilinear).
// Texels outside the source are transparent (WrapMode.Clamp). The source holds only the texels the region needs.
struct Params { sourceSize: vec2<i32>, size: vec2<u32>, stepWhole: vec2<i32>, stepFraction: vec2<u32>, scale: vec2<f32> }

@group(0) @binding(0) var<uniform> p: Params;
@group(0) @binding(1) var<storage, read> source: array<u32>;
@group(0) @binding(2) var<storage, read> whole: array<vec2<i32>>;     // The first texel coordinate of every row,
@group(0) @binding(3) var<storage, read> fraction: array<vec2<u32>>;  // and its fraction in 1/2^32.
@group(0) @binding(4) var<storage, read_write> result: array<u32>;

$PACK
fn texel(x: i32, y: i32) -> u32 {
	if (x < 0 || y < 0 || x >= p.sourceSize.x || y >= p.sourceSize.y) { return 0u; }
	return source[u32(y * p.sourceSize.x + x)];
}

fn weight(d: f32) -> f32 {
	let t = abs(d);
	if ($TENT) { return max(0.0, 1.0 - t); }
	if (t < 1.0) { return (1.5 * t - 2.5) * t * t + 1.0; }
	if (t < 2.0) { return ((-0.5 * t + 2.5) * t - 4.0) * t + 2.0; }
	return 0.0;
}

fn lerp8(a: vec4<u32>, b: vec4<u32>, f: u32) -> vec4<u32> {
	return (a * (256u - f) + b * f + 128u) >> vec4<u32>(8u);
}

fn bytes(c: u32) -> vec4<u32> {
	return vec4<u32>(c & 0xffu, (c >> 8u) & 0xffu, (c >> 16u) & 0xffu, c >> 24u);
}

@compute @workgroup_size(8, 8)
fn main(@builtin(global_invocation_id) id: vec3<u32>) {
	if (id.x >= p.size.x || id.y >= p.size.y) { return; }
	// start + x * step in 32.32 fixed point, which holds the steps of the CPU (floats) exactly; x is below 65536.
	let low = id.x * (p.stepFraction & vec2<u32>(0xffffu));
	let high = id.x * (p.stepFraction >> vec2<u32>(16u)) + (low >> vec2<u32>(16u));
	let product = (high << vec2<u32>(16u)) | (low & vec2<u32>(0xffffu));
	let f = fraction[id.y] + product;
	let carry = select(vec2<i32>(0), vec2<i32>(1), f < product);
	let base = whole[id.y] + i32(id.x) * p.stepWhole + vec2<i32>(high >> vec2<u32>(16u)) + carry;
	let o = id.y * p.size.x + id.x;
	// No texel of the kernel lies in the image.
	if (any(base < vec2<i32>(-$REACH)) || any(base >= p.sourceSize + vec2<i32>($REACH))) {
		result[o] = 0u;
		return;
	}
	if ($BILINEAR) {
		// The weight in 1/256, rounded half to even.
		let up = (f >> vec2<u32>(24u)) & vec2<u32>(1u);
		let w = (f >> vec2<u32>(24u)) + select(vec2<u32>(0u), vec2<u32>(1u), (f & vec2<u32>(0xffffffu)) + up > vec2<u32>(0x800000u));
		let top = lerp8(bytes(texel(base.x, base.y)), bytes(texel(base.x + 1, base.y)), w.x);
		let bottom = lerp8(bytes(texel(base.x, base.y + 1)), bytes(texel(base.x + 1, base.y + 1)), w.x);
		let c = lerp8(top, bottom, w.y);
		result[o] = c.x | (c.y << 8u) | (c.z << 16u) | (c.w << 24u);
		return;
	}
	let r = vec2<f32>(f) / 4294967296.0;
	var wx: array<f32, $TAPS>;
	var total = vec2<f32>(0.0);
	var sum = vec4<f32>(0.0);
	for (var i = 0; i < $TAPS; i++) {
		wx[i] = weight((f32(i - $REACH + 1) - r.x) / p.scale.x);
		total.x += wx[i];
	}
	for (var j = 0; j < $TAPS; j++) {
		let wy = weight((f32(j - $REACH + 1) - r.y) / p.scale.y);
		total.y += wy;
		var row = vec4<f32>(0.0);
		for (var i = 0; i < $TAPS; i++) {
			row += unpack(texel(base.x + i - $REACH + 1, base.y + j - $REACH + 1)) * wx[i];
		}
		sum += row * wy;
	}
	result[o] = pack(sum / (total.x * total.y));
}
