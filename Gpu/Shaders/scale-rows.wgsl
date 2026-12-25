// The horizontal pass of an unrotated resampling.
struct Params { sourceWidth: u32, width: u32, height: u32, tapsX: u32, tapsY: u32 }

@group(0) @binding(0) var<uniform> p: Params;
@group(0) @binding(1) var<storage, read> source: array<vec4<f32>>;
@group(0) @binding(2) var<storage, read> first: array<i32>;
@group(0) @binding(3) var<storage, read> weights: array<f32>;
@group(0) @binding(4) var<storage, read_write> result: array<u32>;

$PACK
@compute @workgroup_size(8, 8)
fn main(@builtin(global_invocation_id) id: vec3<u32>) {
	if (id.x >= p.width || id.y >= p.height) { return; }
	var sum = vec4<f32>(0.0);
	for (var t = 0u; t < p.tapsX; t++) {
		let w = weights[id.x * p.tapsX + t];
		if (w != 0.0) { sum += source[id.y * p.sourceWidth + u32(first[id.x]) + t] * w; }
	}
	result[id.y * p.width + id.x] = pack(sum);
}
