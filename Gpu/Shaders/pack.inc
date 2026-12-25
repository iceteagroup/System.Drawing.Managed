fn unpack(c: u32) -> vec4<f32> {
	return vec4<f32>(vec4<u32>(c & 0xffu, (c >> 8u) & 0xffu, (c >> 16u) & 0xffu, c >> 24u));
}

// ImageSampler.Pack: alpha 0..255, colours 0..alpha, rounded half up.
fn pack(v: vec4<f32>) -> u32 {
	let a = floor(clamp(v.w, 0.0, 255.0) + 0.5);
	let c = vec3<u32>(floor(clamp(v.xyz, vec3<f32>(0.0), vec3<f32>(a)) + 0.5));
	return c.x | (c.y << 8u) | (c.z << 16u) | (u32(a) << 24u);
}
