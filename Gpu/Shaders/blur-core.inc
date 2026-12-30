// One axis of SDM's three box blurs (GaussianBlur.cs), one invocation per segment of a line, all three boxes in one sweep.
// A box is a running sum: next = last + (the value entering) - (the value leaving). The second box reads the first at
// two places and the third reads the second at two, so four sums of the first box, two of the second and one of the
// third run side by side, each at its own distance, and no intermediate line is stored. Every box ends at the edges of
// the line (its outside is transparent, or its first and last value repeated), as in SDM.
// A segment in the middle of a line starts early enough for all sums to be complete at its first pixel: more work, but
// far more of it at the same time, which GPUs need.
// The integer sums are exact modulo 2^32 and the final one fits, so the only rounding is the division.
// The result is stored transposed: the second pass (the rows) also runs down memory its workgroup shares.
struct Params { lines: u32, length: i32, duplicate: u32, shift: u32, left: vec4<i32>, right: vec4<i32>, factor: f32, segment: i32 }

@group(0) @binding(0) var<uniform> p: Params;
@group(0) @binding(1) var<storage, read> source: array<u32>;
@group(0) @binding(2) var<storage, read_write> result: array<u32>;

const ROWS = $ROWS;
const EVEN = $EVEN;

fn load(line: u32, i: i32) -> vec4<i32> {
	var k = i;
	if (k < 0 || k >= p.length) {
		if (p.duplicate == 0u) { return vec4<i32>(0); }
		k = clamp(k, 0, p.length - 1);
	}
	let o = u32(k) * lineStride() + line;
	if (ROWS) {
		let a = source[o * 2u];
		let b = source[o * 2u + 1u];
		return vec4<i32>(i32(a & 0xffffu), i32(a >> 16u), i32(b & 0xffffu), i32(b >> 16u));
	}
	let c = source[o];
	return vec4<i32>(i32(c & 0xffu), i32((c >> 8u) & 0xffu), i32((c >> 16u) & 0xffu), i32(c >> 24u)) << vec4<u32>(p.shift);
}

fn loadFrom(line: u32, i: i32, nothing: i32) -> vec4<i32> {
	if (i < nothing) { return vec4<i32>(0); }
	return load(line, i);
}

// The value of a box at pixel i from the one before, its first value and the change.
fn next(last: vec4<i32>, i: i32, first: vec4<i32>, change: vec4<i32>) -> vec4<i32> {
	if (i > 0 && i < p.length) { return last + change; }
	if (i == 0) { return first; }
	if (p.duplicate == 0u) { return vec4<i32>(0); }
	return select(last, first, i < 0);
}

fn blur(line: u32, index: u32) {
	let start = i32(index) * p.segment;
	let end = min(start + p.segment, p.length);
	if (start >= end) { return; }
	// The first values of the first and second box.
	var a0 = vec4<i32>(0);
	for (var k = -p.left.x; k <= p.right.x; k++) { a0 += load(line, k); }
	let outside = i32(p.duplicate);
	var b0 = a0 * (1 + outside * p.left.y);
	var a = a0;
	for (var k = 1; k <= p.right.y; k++) {
		a = next(a, k, a0, load(line, k + p.right.x) - load(line, k - p.left.x - 1));
		b0 += a;
	}

	let reach = p.right.x + p.right.y + p.right.z;
	let d = p.left.x + p.right.x + 1;
	let e = p.left.z + p.right.z + 1;
	var a1 = a0 * outside;
	var a2 = a1;
	var a3 = a1;
	var a4 = a1;
	var b1 = b0 * outside;
	var b2 = b1;
	var c = b1 * e;
	var first = -reach;
	var nothing = -0x40000000;
	let all = 2 * d + e;
	if (start - all > all) {
		// The values before are taken as zero, and have left the boxes when the segment begins.
		first = start - all;
		nothing = first + reach;
		a1 = vec4<i32>(0);
		a2 = a1;
		a3 = a1;
		a4 = a1;
		b1 = a1;
		b2 = a1;
		c = a1;
	}
	for (var i = first; i < end; i++) {
		let x0 = loadFrom(line, i + reach, nothing);
		let x1 = loadFrom(line, i + reach - d, nothing);
		let x2 = loadFrom(line, i + reach - 2 * d, nothing);
		var x3 = x1;
		var x4 = x2;
		if (EVEN) {
			x3 = loadFrom(line, i + reach - e, nothing);
			x4 = loadFrom(line, i + reach - e - d, nothing);
		}
		let x5 = loadFrom(line, i + reach - e - 2 * d, nothing);
		let j1 = i + p.right.z;
		let j2 = j1 - e;
		a1 = next(a1, j1 + p.right.y, a0, x0 - x1);
		a2 = next(a2, j1 + p.right.y - d, a0, x1 - x2);
		a3 = next(a3, j2 + p.right.y, a0, x3 - x4);
		a4 = next(a4, j2 + p.right.y - d, a0, x4 - x5);
		b1 = next(b1, j1, b0, a1 - a2);
		b2 = next(b2, j2, b0, a3 - a4);
		c += b1 - b2;
		if (i >= start) {
			store(line, u32(i), vec4<u32>(vec4<f32>(bitcast<vec4<u32>>(c)) * p.factor + 0.5));
		}
	}
}
