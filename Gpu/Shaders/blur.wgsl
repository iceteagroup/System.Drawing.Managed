// The blur of premultiplied pixels: a line of an invocation is one column (or row) of pixels.
$CORE
fn lineStride() -> u32 { return p.lines; }

fn store(line: u32, i: u32, v: vec4<u32>) {
	let o = line * u32(p.length) + i;
	if (ROWS) {
		result[o] = v.x | (v.y << 8u) | (v.z << 16u) | (v.w << 24u);
	} else {
		result[o * 2u] = v.x | (v.y << 16u);
		result[o * 2u + 1u] = v.z | (v.w << 16u);
	}
}

@compute @workgroup_size(32, 2)
fn main(@builtin(global_invocation_id) id: vec3<u32>) {
	if (id.x < p.lines) { blur(id.x, id.y); }
}
