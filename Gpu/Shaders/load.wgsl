// Copies an area of a picture from its texture to a buffer, where the blur reads it.
struct Params { origin: vec2<i32>, size: vec2<u32> }

@group(0) @binding(0) var<uniform> p: Params;
@group(0) @binding(1) var picture: texture_2d<f32>;
@group(0) @binding(2) var<storage, read_write> result: array<u32>;

@compute @workgroup_size(8, 8)
fn main(@builtin(global_invocation_id) id: vec3<u32>) {
	if (id.x >= p.size.x || id.y >= p.size.y) { return; }
	let c = vec4<u32>(textureLoad(picture, p.origin + vec2<i32>(id.xy), 0) * 255.0 + 0.5);
	result[id.y * p.size.x + id.x] = c.z | (c.y << 8u) | (c.x << 16u) | (c.w << 24u);
}
