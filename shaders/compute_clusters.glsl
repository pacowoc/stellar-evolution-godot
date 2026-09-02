#[compute]
#version 450

layout(local_size_x = 8, local_size_y = 8, local_size_z = 8) in;

struct Cluster {
	vec4 position_radius;
	vec4 properties;
	vec4 orientation;
	ivec4 location;
};

layout(set = 0, binding = 0, std430) restrict buffer ClusterOutput {
	Cluster clusters[];
} output_data;

layout(set = 0, binding = 1, std430) restrict buffer Params {
	ivec4 basic;
	ivec4 chunk;
	vec4 volume;
	vec4 origin;
	vec4 generation;
	vec4 density;
	vec4 radius;
	vec4 shape;
	vec4 alignment;
} params;

layout(set = 0, binding = 2, std430) buffer ClusterCount {
	uint count;
} output_count;

vec3 hash3(vec3 p) {
	vec3 p3 = fract(p * vec3(0.5788, 0.1030, -0.2773));
	p3 += dot(p3, p3.yxz + 33.33);
	return fract((p3.xxy + p3.yxx) * p3.zyx);
}

float hash_value(vec3 p) {
	return hash3(p).x;
}

float value_noise(vec3 p) {
	vec3 p_int = floor(p);
	vec3 p_frac = fract(p);

	float a = hash_value(p_int);
	float b = hash_value(p_int + vec3(1, 0, 0));
	float c = hash_value(p_int + vec3(0, 1, 0));
	float d = hash_value(p_int + vec3(1, 1, 0));
	float e = hash_value(p_int + vec3(0, 0, 1));
	float f = hash_value(p_int + vec3(1, 0, 1));
	float g = hash_value(p_int + vec3(0, 1, 1));
	float h = hash_value(p_int + vec3(1, 1, 1));

	vec3 u = p_frac * p_frac * (3.0 - 2.0 * p_frac);

	return mix(
		mix(
			mix(a, b, u.x),
			mix(c, d, u.x),
			u.y
		),
		mix(
			mix(e, f, u.x),
			mix(g, h, u.x),
			u.y
		),
		u.z
	);
}

float fbm_value(vec3 p, uint octave_count) {
	float value = 0.0;
	float amp = 0.5;
	float freq = 1.0;
	float norm = 0.0;

	for (uint i = 0; i < octave_count; i++) {
		value += amp * value_noise(p * freq);
		norm += amp;
		freq *= 2.0;
		amp *= 0.5;
	}

	return value / norm;
}

vec3 domain_warp(vec3 p, uint seed, uint octave_count) {
	const float STRENGTH = 1.2;
	const float FREQ = 0.8;

	vec3 seed_offset = vec3(
		float(seed & 0xFFFFu) * 0.0003051804,
		float((seed >> 16u) & 0xFFFFu) * 0.0003051804,
		float((seed >> 8u) & 0xFFFFu) * 0.0003051804
	);

	vec3 o1 = vec3(1.7, 9.2, 3.4) + seed_offset;
	vec3 o2 = vec3(8.3, 2.8, 6.7) + seed_offset;
	vec3 o3 = vec3(4.5, 7.1, 1.2) + seed_offset;

	float n1 = fbm_value(p * FREQ + o1, octave_count);
	float n2 = fbm_value(p * FREQ + o2, octave_count);
	float n3 = fbm_value(p * FREQ + o3, octave_count);

	return p + vec3(n1, n2, n3) * STRENGTH;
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

	for (int x = -1; x <= 1; x++) {
		for (int y = -1; y <= 1; y++) {
			for (int z = -1; z <= 1; z++) {
				vec3 iv = vec3(x, y, z);
				vec3 dv = iv - f;

				vec3 q =
					dv +
					0.99 *
					hash3(n + iv + seed_base);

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

float get_noise_base(vec3 p, uint seed, uint octave_count) {
	vec3 warped = domain_warp(p, seed, octave_count);

	vec4 w = worleyF1F4(
		warped,
		seed,
		1.0
	);

	float v1 = pow(
		sqrt(w.x / w.z),
		20.0
	);

	float v2 = pow(
		sqrt(w.x / w.w),
		20.0
	);

	return clamp(
		0.25 * v1 +
		0.75 * v2,
		0.0,
		1.0
	);
}

vec3 cell_random_position(ivec3 cell, uint seed) {
	vec3 p =
		vec3(cell) +
		vec3(17.13, 53.71, 91.37);

	p += float(seed) *
		vec3(0.00131, 0.00217, 0.00371);

	return hash3(p);
}

float cell_random(ivec3 cell, uint seed, uint channel) {
	vec3 p =
		vec3(cell) +
		vec3(17.13, 53.71, 91.37);

	p += float(seed) *
		vec3(0.00131, 0.00217, 0.00371);

	p += float(channel) *
		vec3(31.71, 67.13, 97.91);

	return hash_value(p);
}

uint hash_uint(uint x) {
	x ^= x >> 16u;
	x *= 0x7FEB352Du;
	x ^= x >> 15u;
	x *= 0x846CA68Bu;
	x ^= x >> 16u;
	return x;
}

uint get_chunk_seed() {
	uint h = uint(params.basic.x);

	h ^= hash_uint(
		uint(params.chunk.x) *
		0x9E3779B9u
	);

	h ^= hash_uint(
		uint(params.chunk.y) *
		0x85EBCA6Bu
	);

	h ^= hash_uint(
		uint(params.chunk.z) *
		0xC2B2AE35u
	);

	return hash_uint(h);
}

float sample_exponential(
	float x_min,
	float x_max,
	float half_life,
	float random_value
) {
	float lambda = log(2.0) / half_life;

	float f_min =
		1.0 -
		exp(-lambda * x_min);

	float f_max =
		1.0 -
		exp(-lambda * x_max);

	float f = mix(
		f_min,
		f_max,
		random_value
	);

	return -log(1.0 - f) / lambda;
}

vec4 quaternion_from_axis_angle(
	vec3 axis,
	float angle
) {
	float half_angle = angle * 0.5;
	float s = sin(half_angle);

	return vec4(
		axis * s,
		cos(half_angle)
	);
}

vec4 quaternion_mul(
	vec4 q1,
	vec4 q2
) {
	return vec4(
		q1.w * q2.x +
		q1.x * q2.w +
		q1.y * q2.z -
		q1.z * q2.y,

		q1.w * q2.y -
		q1.x * q2.z +
		q1.y * q2.w +
		q1.z * q2.x,

		q1.w * q2.z +
		q1.x * q2.y -
		q1.y * q2.x +
		q1.z * q2.w,

		q1.w * q2.w -
		q1.x * q2.x -
		q1.y * q2.y -
		q1.z * q2.z
	);
}

vec3 compute_density_gradient(
	vec3 p,
	uint seed,
	uint octave_count
) {
	float eps = 0.001;
	vec3 grad;

	grad.x = (
		get_noise_base(
			p + vec3(eps, 0.0, 0.0),
			seed,
			octave_count
		) -
		get_noise_base(
			p - vec3(eps, 0.0, 0.0),
			seed,
			octave_count
		)
	) / (2.0 * eps);

	grad.y = (
		get_noise_base(
			p + vec3(0.0, eps, 0.0),
			seed,
			octave_count
		) -
		get_noise_base(
			p - vec3(0.0, eps, 0.0),
			seed,
			octave_count
		)
	) / (2.0 * eps);

	grad.z = (
		get_noise_base(
			p + vec3(0.0, 0.0, eps),
			seed,
			octave_count
		) -
		get_noise_base(
			p - vec3(0.0, 0.0, eps),
			seed,
			octave_count
		)
	) / (2.0 * eps);

	return grad;
}

vec4 align_orientation_to_filament(
	vec3 gradient,
	float random_rotation,
	float alignment_strength
) {
	float grad_len = length(gradient);

	if (grad_len < 0.0001) {
		return quaternion_from_axis_angle(
			vec3(0.0, 1.0, 0.0),
			random_rotation * 6.28318530718
		);
	}

	vec3 grad_dir = normalize(gradient);

	vec3 up =
		abs(grad_dir.y) < 0.9
		? vec3(0.0, 1.0, 0.0)
		: vec3(1.0, 0.0, 0.0);

	vec3 tangent1 = normalize(
		cross(
			grad_dir,
			up
		)
	);

	vec3 tangent2 = normalize(
		cross(
			grad_dir,
			tangent1
		)
	);

	float angle =
		random_rotation *
		6.28318530718;

	vec3 filament_dir = normalize(
		tangent1 * cos(angle) +
		tangent2 * sin(angle)
	);

	vec3 random_dir = normalize(
		vec3(
			sin(random_rotation * 7.3) *
			cos(random_rotation * 11.7),

			sin(random_rotation * 13.1) *
			sin(random_rotation * 5.9),

			cos(random_rotation * 3.7)
		)
	);

	filament_dir = normalize(
		mix(
			random_dir,
			filament_dir,
			alignment_strength
		)
	);

	vec3 local_z = filament_dir;

	vec3 local_y = normalize(
		cross(
			grad_dir,
			filament_dir
		)
	);

	vec3 local_x = cross(
		local_y,
		local_z
	);

	mat3 rot_mat = mat3(
		local_x.x,
		local_y.x,
		local_z.x,

		local_x.y,
		local_y.y,
		local_z.y,

		local_x.z,
		local_y.z,
		local_z.z
	);

	float trace =
		rot_mat[0][0] +
		rot_mat[1][1] +
		rot_mat[2][2];

	vec4 quat;

	if (trace > 0.0) {
		float s =
			0.5 /
			sqrt(trace + 1.0);

		quat = vec4(
			(
				rot_mat[2][1] -
				rot_mat[1][2]
			) * s,

			(
				rot_mat[0][2] -
				rot_mat[2][0]
			) * s,

			(
				rot_mat[1][0] -
				rot_mat[0][1]
			) * s,

			0.25 / s
		);
	} else if (
		rot_mat[0][0] >
		rot_mat[1][1] &&
		rot_mat[0][0] >
		rot_mat[2][2]
	) {
		float s =
			2.0 *
			sqrt(
				1.0 +
				rot_mat[0][0] -
				rot_mat[1][1] -
				rot_mat[2][2]
			);

		quat = vec4(
			0.25 * s,

			(
				rot_mat[0][1] +
				rot_mat[1][0]
			) / s,

			(
				rot_mat[0][2] +
				rot_mat[2][0]
			) / s,

			(
				rot_mat[2][1] -
				rot_mat[1][2]
			) / s
		);
	} else if (
		rot_mat[1][1] >
		rot_mat[2][2]
	) {
		float s =
			2.0 *
			sqrt(
				1.0 +
				rot_mat[1][1] -
				rot_mat[0][0] -
				rot_mat[2][2]
			)
		;

		quat = vec4(
			(
				rot_mat[0][1] +
				rot_mat[1][0]
			) / s,

			0.25 * s,

			(
				rot_mat[1][2] +
				rot_mat[2][1]
			) / s,

			(
				rot_mat[0][2] -
				rot_mat[2][0]
			) / s
		);
	} else {
		float s =
			2.0 *
			sqrt(
				1.0 +
				rot_mat[2][2] -
				rot_mat[0][0] -
				rot_mat[1][1]
			);

		quat = vec4(
			(
				rot_mat[0][2] +
				rot_mat[2][0]
			) / s,

			(
				rot_mat[1][2] +
				rot_mat[2][1]
			) / s,

			0.25 * s,

			(
				rot_mat[1][0] -
				rot_mat[0][1]
			) / s
		);
	}

	return normalize(quat);
}

void main() {
	ivec3 cell = ivec3(
		gl_GlobalInvocationID.xyz
	);

	int cells = params.basic.z;

	if (
		cell.x >= cells ||
		cell.y >= cells ||
		cell.z >= cells
	) {
		return;
	}

	uint universe_seed = uint(params.basic.x);
	uint chunk_seed = get_chunk_seed();

	// --------------------------------------------------------
	// Local position inside this chunk.
	//
	// Range:
	// [-0.5, +0.5]
	//
	// Every chunk therefore occupies exactly one unit.
	// --------------------------------------------------------

	float cell_size =
		1.0 / float(cells);

	vec3 rand_pos =
		cell_random_position(
			cell,
			chunk_seed
		);

	rand_pos = mix(
		vec3(0.5),
		rand_pos,
		params.generation.x
	);

	vec3 local_chunk_pos =
		vec3(-0.5) +
		(
			vec3(cell) +
			rand_pos
		) *
		cell_size;

	// --------------------------------------------------------
	// Global layer-3 chunk-space position.
	//
	// IMPORTANT:
	//
	// params.chunk is the layer-3 coordinate.
	//
	// chunk  0 -> [-0.5, +0.5]
	// chunk  1 -> [+0.5, +1.5]
	// chunk -1 -> [-1.5, -0.5]
	// --------------------------------------------------------

	vec3 global_chunk_pos =
		local_chunk_pos +
		vec3(params.chunk);

	// --------------------------------------------------------
	// Continuous universe field position.
	//
	// params.origin contains only the coarser layers.
	// params.chunk contains layer 3.
	// --------------------------------------------------------

	vec3 field_pos =
		global_chunk_pos *
		params.volume.xyz +
		params.origin.xyz;

	float density =
		get_noise_base(
			field_pos,
			universe_seed,
			uint(params.basic.y)
		);

	if (density <= params.density.x) {
		return;
	}

	float normalized_density =
		clamp(
			(
				density -
				params.density.x
			) /
			max(
				1.0 - params.density.x,
				0.000001
			),
			0.0,
			1.0
		);

	float probability =
		pow(
			normalized_density,
			params.density.y
		) *
		params.density.z;

	float spawn_random =
		cell_random(
			cell,
			chunk_seed,
			0u
		);

	if (spawn_random > probability) {
		return;
	}

	float radius_random =
		cell_random(
			cell,
			chunk_seed,
			1u
		);

	float radius =
		sample_exponential(
			params.radius.x,
			params.radius.z,
			params.radius.y,
			radius_random
		);

	float elongation =
		params.shape.x +
		(
			1.0 -
			radius /
			params.radius.z
		) *
		cell_random(
			cell,
			chunk_seed,
			7u
		) *
		(
			params.shape.y -
			params.shape.x
		);

	vec3 density_gradient =
		compute_density_gradient(
			field_pos,
			universe_seed,
			uint(params.basic.y)
		);

	float alignment_random =
		cell_random(
			cell,
			chunk_seed,
			4u
		);

	float spin_random =
		cell_random(
			cell,
			chunk_seed,
			5u
		);

	float extra_random =
		cell_random(
			cell,
			chunk_seed,
			6u
		);

	vec4 orientation =
		align_orientation_to_filament(
			density_gradient,
			alignment_random,
			params.alignment.x
		);

	vec4 spin_quat =
		quaternion_from_axis_angle(
			vec3(0.0, 1.0, 0.0),
			spin_random *
			6.28318530718 *
			0.1
		);

	orientation =
		quaternion_mul(
			spin_quat,
			orientation
		);

	vec4 extra_quat =
		quaternion_from_axis_angle(
			vec3(0.0, 0.0, 1.0),
			extra_random *
			6.28318530718 *
			0.1
		);

	orientation =
		quaternion_mul(
			extra_quat,
			orientation
		);

	uint index =
		atomicAdd(
			output_count.count,
			1u
		);

	uint max_clusters =
		uint(
			params.basic.z *
			params.basic.z *
			params.basic.z
		);

	if (index >= max_clusters) {
		return;
	}

	// --------------------------------------------------------
	// Output position stays LOCAL to the chunk.
	//
	// CPU rebuild() adds the relative chunk coordinate.
	// --------------------------------------------------------

	output_data.clusters[index].position_radius =
		vec4(
			local_chunk_pos,
			radius
		);

	output_data.clusters[index].properties =
		vec4(
			elongation,
			1.0,
			1.0,
			1.0
		);

	output_data.clusters[index].orientation =
		orientation;

	output_data.clusters[index].location =
		ivec4(
			cell,
			0
		);
}
