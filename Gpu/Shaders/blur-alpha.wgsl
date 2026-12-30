// The blur of one byte per pixel (the alpha of a shadow): an invocation blurs four columns (or rows) at once.
$CORE
var<private> block: array<vec4<u32>, 4>;

fn lineStride() -> u32 { return (p.lines + 3u) / 4u; }

fn store(line: u32, i: u32, v: vec4<u32>) {
	block[i & 3u] = v;
	if ((i & 3u) != 3u && i32(i) != p.length - 1) { return; }
	// Four values of four lines, transposed.
	for (var k = 0u; k < 4u; k++) {
		let t = vec4<u32>(block[0][k], block[1][k], block[2][k], block[3][k]);
		let o = (line * 4u + k) * ((u32(p.length) + 3u) / 4u) + i / 4u;
		if (ROWS) {
			result[o] = t.x | (t.y << 8u) | (t.z << 16u) | (t.w << 24u);
		} else {
			result[o * 2u] = t.x | (t.y << 16u);
			result[o * 2u + 1u] = t.z | (t.w << 16u);
		}
	}
	block = array<vec4<u32>, 4>();
}

@compute @workgroup_size(32, 2)
fn main(@builtin(global_invocation_id) id: vec3<u32>) {
	if (id.x < lineStride()) { blur(id.x, id.y); }
}
