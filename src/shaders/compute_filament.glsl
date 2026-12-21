#[compute]
#version 450

layout(local_size_x = 8, local_size_y = 8, local_size_z = 8) in;
layout(rgba16f, set = 0, binding = 0) uniform image3D density_texture;
layout(set = 0, binding = 1, std430) restrict buffer Params {
	int seed;
	int octaves;
	float v_x;
	float v_y;
	float v_z;
	float origin_x;
	float origin_y;
	float origin_z;
} params;


vec3 hash3(vec3 p) {
	vec3 p3 = fract(p * vec3(0.5788, 0.1030, -0.2773));
	p3 += dot(p3, p3.yxz + 33.33);
	return fract((p3.xxy + p3.yxx) * p3.zyx);
}

float hash_value(vec3 p) {
	return hash3(p).x;
}

float value_noise(vec3 p) {
	vec3 p_integer = floor(p);
	vec3 p_fraction = fract(p);

	float a = hash_value(p_integer);
	float b = hash_value(p_integer + vec3(1.0, 0.0, 0.0));
	float c = hash_value(p_integer + vec3(0.0, 1.0, 0.0));
	float d = hash_value(p_integer + vec3(1.0, 1.0, 0.0));
	float e = hash_value(p_integer + vec3(0.0, 0.0, 1.0));
	float f = hash_value(p_integer + vec3(1.0, 0.0, 1.0));
	float g = hash_value(p_integer + vec3(0.0, 1.0, 1.0));
	float h = hash_value(p_integer + vec3(1.0, 1.0, 1.0));
	vec3 u = p_fraction * p_fraction * (3.0 - 2.0 * p_fraction);

	return mix(
		mix(mix(a, b, u.x), mix(c, d, u.x), u.y),
		mix(mix(e, f, u.x), mix(g, h, u.x), u.y),
		u.z
	);
}

float fbm_value(vec3 p, uint octaves) {
	float value = 0.0;
	float amplitude = 0.5;
	float frequency = 1.0;
	float normalization = 0.0;

	for (uint i = 0u; i < octaves; i++) {
		value += amplitude * value_noise(p * frequency);
		normalization += amplitude;
		frequency *= 2.0;
		amplitude *= 0.5;
	}
	return value / normalization;
}

vec3 domain_warp(vec3 p, uint seed, uint octaves) {
	const float warp_strength = 1.2;
	const float warp_freq = 0.8;

	vec3 seed_offset = vec3(
		float(seed & 0xFFFFu) * 0.0003051804,
		float((seed >> 16u) & 0xFFFFu) * 0.0003051804,
		float((seed >> 8u) & 0xFFFFu) * 0.0003051804
	);

	vec3 offset1 = vec3(1.7, 9.2, 3.4) + seed_offset;
	vec3 offset2 = vec3(8.3, 2.8, 6.7) + seed_offset;
	vec3 offset3 = vec3(4.5, 7.1, 1.2) + seed_offset;

	float n1 = fbm_value(p * warp_freq + offset1, octaves);
	float n2 = fbm_value(p * warp_freq + offset2, octaves);
	float n3 = fbm_value(p * warp_freq + offset3, octaves);

	vec3 warp = vec3(n1, n2, n3);

	return p + warp * warp_strength;
}

vec4 worleyF1F4(vec3 p, uint seed, float freq) {
	vec3 n = floor(p * freq);
	vec3 f = fract(p * freq);
	vec3 seed_base = vec3(
		float(seed & 0xFFFFu) * 0.0006054804,
		float((seed >> 16u) & 0xFFFFu) * 0.0002051804,
		float((seed >> 8u) & 0xFFFFu) * 0.0001051804
	);

	float f1 = 1e7;
	float f2 = 1e8;
	float f3 = 1e9;
	float f4 = 1e10;

	const int R = 1;
	for (int x = -R; x <= R; x++) {
		for (int y = -R; y <= R; y++) {
			for (int z = -R; z <= R; z++) {
				vec3 iv = vec3(float(x), float(y), float(z));
				vec3 dv = iv - f;
				vec3 q = dv + 0.99 * hash3(n + iv + seed_base);
				float d = dot(q, q);

				f4 = min(f4, max(f3, d));
				f3 = min(f3, max(f2, d));
				f2 = min(f2, max(f1, d));
				f1 = min(f1, d);
			}
		}
	}
	return vec4(f1, f2, f3, f4);
}

float get_noise_base(vec3 p, uint seed, uint octaves) {
	vec3 warped_p = domain_warp(p, seed, octaves);
	vec4 w = worleyF1F4(warped_p, seed, 1.0);
	float noise_value = 0.25 * pow(sqrt(w.x / w.z), 20.0) + 0.75 * pow(sqrt(w.x / w.w), 20.0);
	return noise_value;
}

void main() {
	ivec3 coord = ivec3(gl_GlobalInvocationID.xyz);
	ivec3 size = imageSize(density_texture);
	
	if (coord.x >= size.x || coord.y >= size.y || coord.z >= size.z)
		return;
	
	vec3 pos = vec3(coord) / float(size.x) - 0.5; 

	float density = get_noise_base(pos * vec3(params.v_x,params.v_y,params.v_z) + vec3(params.origin_x,params.origin_y,params.origin_z), params.seed, params.octaves);

	vec4 color = vec4(1, 1, 1, density);
	imageStore(density_texture, coord, color);
}
