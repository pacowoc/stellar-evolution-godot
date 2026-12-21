#[compute]
#version 450

layout(local_size_x = 8, local_size_y = 8, local_size_z = 8) in;

layout(set = 0, binding = 0, std430) readonly buffer PackParamsBuffer {
	ivec4 info; // x = res
} pack_params;

layout(set = 0, binding = 1, std430) readonly buffer RawVolumeBuffer {
	vec4 voxels[];
} raw_in;

layout(set = 0, binding = 2, std430) readonly buffer StatsBuffer {
	uint max_lum_bits;
} stats;

layout(set = 0, binding = 3, std430) writeonly buffer PackedOutputBuffer {
	uint pixels[];
} packed_out;

void main() {
	ivec3 coord = ivec3(gl_GlobalInvocationID.xyz);
	int res = pack_params.info.x;
	if (coord.x >= res || coord.y >= res || coord.z >= res) {
		return;
	}

	int idx = (coord.z * res + coord.y) * res + coord.x;
	vec4 raw = raw_in.voxels[idx];

	float global_max_lum = max(uintBitsToFloat(stats.max_lum_bits), 1e-5);
	float lum_norm = 1.0 / max(global_max_lum * 0.85, 1e-4);
	const float inv_gamma = 1.0 / 2.2;

	vec3 rgb = raw.rgb * lum_norm;
	float d_raw = raw.a;

	if (rgb.r <= 1e-5 && rgb.g <= 1e-5 && rgb.b <= 1e-5 && d_raw <= 1e-5) {
		packed_out.pixels[idx] = 0u;
		return;
	}

	float peak = max(rgb.r, max(rgb.g, rgb.b));
	vec3 enc_rgb = vec3(0.0);
	if (peak > 1e-5) {
		float compressed = peak / (1.0 + 0.35 * peak);
		vec3 mapped = clamp(rgb * (compressed / peak), 0.0, 1.0);
		enc_rgb = pow(mapped, vec3(inv_gamma));
	}

	float enc_a = 0.0;
	if (d_raw > 1e-5) {
		float d_lin = d_raw / 1.8;
		float d_mapped = clamp(d_lin / (1.0 + 0.35 * d_lin), 0.0, 1.0);
		enc_a = pow(d_mapped, inv_gamma);
	}

	packed_out.pixels[idx] = packUnorm4x8(vec4(enc_rgb, enc_a));
}
