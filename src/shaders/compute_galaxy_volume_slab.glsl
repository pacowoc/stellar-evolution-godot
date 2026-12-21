#[compute]
#version 450

layout(local_size_x = 8, local_size_y = 8, local_size_z = 8) in;

struct ClumpKnot {
	vec4 pos_inv_two_sigma_sq; // xyz = position (kpc), w = 0.5 / sigma^2
	vec4 color_weight;         // rgb = population color, a = weight
};

layout(set = 0, binding = 0, std430) readonly buffer EvalParamsBuffer {
	ivec4 flags;      // x = res, y = isIrregular, z = hasDisk, w = hasBar
	ivec4 counts;     // x = armCount, y = knotCount, z = noiseSeed (bits), w = 0
	vec4 bounds_min;  // xyz = boundsMin (kpc)
	vec4 voxel_step;  // xyz = step (kpc)
	vec4 bulge0;      // x = bToT, y = diskWeight, z = invSersicN, w = sersicBn
	vec4 bulge1;      // x = sersicPn, y = bulgeRe, z = bulgeSoftSq, w = invQ
	vec4 bulge2;      // x = invS, y = bulgeAmp, z = bulgeMaxRaw, w = clumpiness
	vec4 disk0;       // x = hR, y = invHR, z = z0, w = invZ0
	vec4 disk1;       // x = truncR, y = truncWidth, z = armAmp, w = armPhase
	vec4 disk2;       // x = cotPitch, y = armRefR, z = sfActivity, w = 0
	vec4 bar0;        // x = barFrac, y = invBarA, z = invBarB, w = invBarC
	vec4 bar1;        // x = cosBar, y = sinBar, z = 0, w = 0
	vec4 dust0;       // x = invDustHR, y = invDustZ0, z = dustTau, w = 0
	vec4 irr0;        // x = irrScale, y = irrCoreU, z = irrAmp, w = irrWarpFreq
	vec4 irr1;        // x = irrCloudFreq, y = irrDustFreq, z = lobeInvScale, w = lobeWeight
	vec4 irr_lobe;    // xyz = lobe local center (kpc)
	vec4 col_core;    // rgb = CoreOld
	vec4 col_halo;    // rgb = OuterHalo
	vec4 col_inter;   // rgb = InterArm
	vec4 col_young;   // rgb = YoungDisk
} params;

layout(set = 0, binding = 1, std430) readonly buffer KnotsBuffer {
	ClumpKnot knots[];
} knot_data;

layout(set = 0, binding = 2, std430) writeonly buffer PackedOutputBuffer {
	uint pixels[]; // strictly sized for one Z-slab: res * res * slab_depth
} packed_out;

layout(set = 0, binding = 3, std430) readonly buffer SlabInfoBuffer {
	ivec4 slice_info; // x = z_offset, y = slab_depth, z = 0, w = 0
	vec4 norm_info;   // x = lum_norm, y = 0, z = 0, w = 0
} slab_info;

float smooth_step(float edge0, float edge1, float x) {
	float t = clamp((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0);
	return t * t * (3.0 - 2.0 * t);
}

float sech2(float x) {
	if (x > 12.0) {
		return 0.0;
	}
	float e = exp(-2.0 * x);
	float denom = 1.0 + e;
	return (4.0 * e) / (denom * denom);
}

float hash_float(int x, int y, int z, uint seed) {
	uint h = seed;
	h ^= uint(x) * 0x9E3779B9u;
	h ^= uint(y) * 0x85EBCA6Bu;
	h ^= uint(z) * 0xC2B2AE35u;
	h ^= h >> 16u;
	h *= 0x7FEB352Du;
	h ^= h >> 15u;
	h *= 0x846CA68Bu;
	h ^= h >> 16u;
	return float(h >> 8u) * (1.0 / 16777216.0);
}

float value_noise3(float x, float y, float z, uint seed) {
	int ix = int(floor(x));
	int iy = int(floor(y));
	int iz = int(floor(z));

	float fx = x - float(ix);
	float fy = y - float(iy);
	float fz = z - float(iz);

	float ux = fx * fx * (3.0 - 2.0 * fx);
	float uy = fy * fy * (3.0 - 2.0 * fy);
	float uz = fz * fz * (3.0 - 2.0 * fz);

	float c000 = hash_float(ix, iy, iz, seed);
	float c100 = hash_float(ix + 1, iy, iz, seed);
	float c010 = hash_float(ix, iy + 1, iz, seed);
	float c110 = hash_float(ix + 1, iy + 1, iz, seed);
	float c001 = hash_float(ix, iy, iz + 1, seed);
	float c101 = hash_float(ix + 1, iy, iz + 1, seed);
	float c011 = hash_float(ix, iy + 1, iz + 1, seed);
	float c111 = hash_float(ix + 1, iy + 1, iz + 1, seed);

	float x00 = mix(c000, c100, ux);
	float x10 = mix(c010, c110, ux);
	float x01 = mix(c001, c101, ux);
	float x11 = mix(c011, c111, ux);

	float y0 = mix(x00, x10, uy);
	float y1 = mix(x01, x11, uy);
	return mix(y0, y1, uz);
}

float fbm3(float x, float y, float z, uint seed) {
	float val = 0.0;
	float amp = 0.5;
	float freq = 1.0;
	float norm = 0.0;

	int octaves = (params.flags.x >= 512) ? 6 : ((params.flags.x >= 256) ? 5 : 4);
	for (int o = 0; o < octaves; o++) {
		val += amp * value_noise3(x * freq, y * freq, z * freq, seed + uint(o * 7919));
		norm += amp;
		freq *= 2.03;
		amp *= 0.5;
	}
	return val / norm;
}

float ridged_fbm3(float x, float y, float z, uint seed) {
	float val = 0.0;
	float amp = 0.5;
	float freq = 1.0;
	float norm = 0.0;

	int octaves = (params.flags.x >= 512) ? 6 : ((params.flags.x >= 256) ? 5 : 4);
	for (int o = 0; o < octaves; o++) {
		float n = value_noise3(x * freq, y * freq, z * freq, seed + uint(o * 104729));
		float r = 1.0 - abs(2.0 * n - 1.0);
		val += amp * (r * r);
		norm += amp;
		freq *= 2.07;
		amp *= 0.5;
	}
	return val / norm;
}

void main() {
	ivec3 lcoord = ivec3(gl_GlobalInvocationID.xyz);
	int res = params.flags.x;
	int z_offset = slab_info.slice_info.x;
	int slab_depth = slab_info.slice_info.y;

	if (lcoord.x >= res || lcoord.y >= res || lcoord.z >= slab_depth) {
		return;
	}

	int global_z = z_offset + lcoord.z;
	if (global_z >= res) {
		return;
	}

	int out_idx = (lcoord.z * res + lcoord.y) * res + lcoord.x;

	// Keep outermost 1-voxel shell zero for seamless FogVolume trilinear fade
	if (lcoord.x == 0 || lcoord.x == res - 1 ||
		lcoord.y == 0 || lcoord.y == res - 1 ||
		global_z == 0 || global_z == res - 1) {
		packed_out.pixels[out_idx] = 0u;
		return;
	}

	bool is_irregular = params.flags.y != 0;
	bool has_disk = params.flags.z != 0;
	bool has_bar = params.flags.w != 0;

	int arm_count = params.counts.x;
	int knot_count = params.counts.y;
	uint noise_seed = uint(params.counts.z);

	float x = params.bounds_min.x + (float(lcoord.x) + 0.5) * params.voxel_step.x;
	float y = params.bounds_min.y + (float(lcoord.y) + 0.5) * params.voxel_step.y;
	float z = params.bounds_min.z + (float(global_z) + 0.5) * params.voxel_step.z;
	float abs_y = abs(y);

	float x_sq = x * x;
	float z_sq = z * z;
	float r_cyl = sqrt(x_sq + z_sq);

	float b_to_t = params.bulge0.x;
	float disk_weight = params.bulge0.y;
	float inv_sersic_n = params.bulge0.z;
	float sersic_bn = params.bulge0.w;

	float sersic_pn = params.bulge1.x;
	float bulge_re = params.bulge1.y;
	float bulge_soft_sq = params.bulge1.z;
	float inv_q = params.bulge1.w;

	float inv_s = params.bulge2.x;
	float bulge_amp = params.bulge2.y;
	float bulge_max_raw = params.bulge2.z;
	float clumpiness = params.bulge2.w;

	float h_r = params.disk0.x;
	float inv_h_r = params.disk0.y;
	float z0 = params.disk0.z;
	float inv_z0 = params.disk0.w;

	float trunc_r = params.disk1.x;
	float trunc_width = params.disk1.y;
	float arm_amp = params.disk1.z;
	float arm_phase = params.disk1.w;

	float cot_pitch = params.disk2.x;
	float arm_ref_r = params.disk2.y;
	float sf_activity = params.disk2.z;

	float inv_dust_hr = params.dust0.x;
	float inv_dust_z0 = params.dust0.y;
	float dust_tau = params.dust0.z;

	float sech_disk = has_disk ? sech2(abs_y * inv_z0) : 0.0;
	float sech_dust = (!is_irregular && dust_tau > 0.0) ? sech2(abs_y * inv_dust_z0) : 0.0;

	const vec3 ob_col = vec3(0.52, 0.74, 1.00);
	const vec3 hii_col = vec3(1.00, 0.44, 0.62);

	// 1. Deprojected 3D Sersic bulge / elliptical (Prugniel & Simien 1997; Lima Neto et al. 1999)
	float rho_bulge = 0.0;
	float bulge_u = 0.0;
	if (!is_irregular && b_to_t > 0.001) {
		float z_over_q = z * inv_q;
		float y_over_s = y * inv_s;
		float m = sqrt(x_sq + z_over_q * z_over_q + y_over_s * y_over_s + bulge_soft_sq);
		bulge_u = max(m / bulge_re, 1e-5);
		float raw = bulge_amp * pow(bulge_u, -sersic_pn) * exp(-sersic_bn * pow(bulge_u, inv_sersic_n));
		rho_bulge = min(raw, bulge_max_raw);
		if (has_disk) {
			rho_bulge *= 1.0 - smooth_step(1.8, 3.2, bulge_u);
		}
	}

	// 2. Exponential sech^2 disk or triaxial puffy irregular
	float rho_disk = 0.0;
	float rho_arm_sf = 0.0;
	float spiral_shock = 0.0;
	float dust_density = 0.0;

	vec3 bulge_col = params.col_core.rgb;
	vec3 disk_col = params.col_inter.rgb;
	vec3 sf_col = ob_col;

	if (is_irregular) {
		float irr_scale = params.irr0.x;
		float irr_core_u = params.irr0.y;
		float irr_amp = params.irr0.z;
		float irr_warp_freq = params.irr0.w;
		float irr_cloud_freq = params.irr1.x;
		float irr_dust_freq = params.irr1.y;
		float lobe_inv_scale = params.irr1.z;
		float lobe_weight = params.irr1.w;

		float r3d = sqrt(x_sq + y * y + z_sq);
		if (r3d < 2.75 * irr_scale) {
			float wx = (fbm3(x * irr_warp_freq + 11.3, y * irr_warp_freq, z * irr_warp_freq, noise_seed) - 0.5) * 0.85 * irr_scale;
			float wy = (fbm3(x * irr_warp_freq, y * irr_warp_freq + 23.7, z * irr_warp_freq, noise_seed + 101u) - 0.5) * 0.85 * irr_scale;
			float wz = (fbm3(x * irr_warp_freq, y * irr_warp_freq, z * irr_warp_freq + 37.1, noise_seed + 211u) - 0.5) * 0.85 * irr_scale;
			float ux = x + wx;
			float uy = y + wy;
			float uz = z + wz;

			float uz_q = uz * inv_q;
			float uy_s = uy * inv_s;
			float m_norm = max(sqrt((ux * ux + uz_q * uz_q + uy_s * uy_s) / (irr_scale * irr_scale) + irr_core_u * irr_core_u), 1e-5);
			float main_env = irr_amp * pow(m_norm, -sersic_pn * 0.45) * exp(-sersic_bn * pow(m_norm, inv_sersic_n));

			float dlx = ux - params.irr_lobe.x;
			float dly = uy - params.irr_lobe.y;
			float dlz = uz - params.irr_lobe.z;
			float dlz_q = dlz * inv_q;
			float dly_s = dly * inv_s;
			float lobe_r = sqrt(dlx * dlx + dlz_q * dlz_q + dly_s * dly_s) * lobe_inv_scale;
			float lobe_env = lobe_weight * exp(-1.35 * lobe_r);

			float outer_taper = 1.0 - smooth_step(1.85 * irr_scale, 2.75 * irr_scale, r3d);
			float env = (main_env + lobe_env) * outer_taper;

			float cloud_fbm = fbm3(ux * irr_cloud_freq, uy * irr_cloud_freq, uz * irr_cloud_freq, noise_seed + 307u);
			float cloud_ridge = ridged_fbm3(ux * irr_cloud_freq * 1.25, uy * irr_cloud_freq * 1.25, uz * irr_cloud_freq * 1.25, noise_seed + 431u);
			float cloud_mix = 0.55 * cloud_fbm + 0.45 * cloud_ridge;
			float cloud_mod = 0.08 + 1.38 * pow(max(0.0, cloud_mix * 1.28 - 0.16), 1.75);

			rho_bulge = env * 0.12 * exp(-1.0 * m_norm);
			rho_disk = env * cloud_mod;
			rho_arm_sf = env * pow(max(0.0, cloud_mix - 0.36) / 0.64, 1.70) * (0.55 + 0.90 * clumpiness);

			// Patchy 3D stellar population age contrast
			float pop_freq = irr_cloud_freq * 0.62;
			float pop_fbm = fbm3(
				ux * pop_freq + 17.3,
				uy * pop_freq - 11.9,
				uz * pop_freq + 23.1,
				noise_seed + 919u
			);
			if (pop_fbm < 0.45) {
				float t_warm = 1.0 - smooth_step(0.20, 0.45, pop_fbm);
				disk_col = mix(params.col_inter.rgb, params.col_core.rgb, t_warm * 0.55);
			} else if (pop_fbm < 0.65) {
				float t_mid = smooth_step(0.45, 0.65, pop_fbm);
				disk_col = mix(params.col_inter.rgb, params.col_young.rgb, t_mid);
			} else {
				float t_young = smooth_step(0.65, 0.85, pop_fbm);
				disk_col = mix(params.col_young.rgb, ob_col, t_young * 0.72);
			}

			float hii_mix = smooth_step(0.62, 0.88, cloud_fbm) * 0.38;
			sf_col = mix(ob_col, hii_col, hii_mix);

			if (dust_tau > 0.0) {
				float d_ellip = sqrt(
					(ux * inv_dust_hr) * (ux * inv_dust_hr) +
					(uz * inv_dust_hr * inv_q) * (uz * inv_dust_hr * inv_q) +
					(uy * inv_dust_z0) * (uy * inv_dust_z0)
				);
				float dust_fbm = fbm3(ux * irr_dust_freq + 5.7, uy * irr_dust_freq - 8.3, uz * irr_dust_freq + 14.1, noise_seed + 509u);
				float dust_patch = smooth_step(0.42, 0.78, dust_fbm) * (0.50 + 0.85 * cloud_ridge);
				dust_density = dust_tau * exp(-d_ellip * 1.15) * dust_patch * 1.55 * outer_taper;
			}
		}
	} else if (has_disk && sech_disk > 1e-4) {
		float radial_trunc = 1.0 - smooth_step(trunc_r - trunc_width, trunc_r + trunc_width, r_cyl);
		if (radial_trunc > 1e-4) {
			float base_disk = disk_weight * exp(-r_cyl * inv_h_r) * sech_disk * radial_trunc;
			float thick_warm = smooth_step(0.55 * z0, 2.2 * z0, abs_y);

			float nx = x * 0.72 / max(h_r * 0.45, 0.3);
			float ny = y * 1.15 / max(z0 * 1.8, 0.15);
			float nz = z * 0.72 / max(h_r * 0.45, 0.3);
			float fbm = fbm3(nx, ny, nz, noise_seed);

			float arm_ridge = 0.0;
			float arm_radial_mask = 0.0;
			if (arm_count > 0) {
				float theta = (r_cyl > 1e-6) ? atan(z, x) : 0.0;
				float log_term = log(max(r_cyl, arm_ref_r) / arm_ref_r) * cot_pitch;
				float phase_warp = (fbm - 0.5) * 1.45;
				float phi = float(arm_count) * (theta - arm_phase - log_term) + phase_warp;

				float arm_wave = 0.5 + 0.5 * cos(phi);
				arm_ridge = pow(max(arm_wave, 0.0), 2.8);
				arm_radial_mask = smooth_step(0.18 * h_r, 0.95 * h_r, r_cyl);

				float disk_ridge = ridged_fbm3(nx * 1.35 + 4.1, ny * 1.35, nz * 1.35 - 7.3, noise_seed + 419u);
				float spur_boost = arm_ridge * (0.65 + 0.85 * disk_ridge);
				float arm_boost = 1.0 + arm_amp * arm_radial_mask * (2.15 * spur_boost - 0.38);
				float floc = (1.0 - clumpiness * 0.45) + clumpiness * (0.35 + 1.15 * disk_ridge);

				rho_disk = base_disk * max(0.06, arm_boost) * max(0.20, floc);
				rho_arm_sf = base_disk * arm_radial_mask * spur_boost * max(0.18, disk_ridge * 1.55) * (0.45 + 0.65 * clumpiness) * (1.0 - 0.65 * thick_warm);
				spiral_shock = arm_radial_mask * pow(max(0.5 + 0.5 * cos(phi - 0.55), 0.0), 3.4);
			} else {
				float floc = 1.0 + clumpiness * 0.4 * (fbm - 0.5);
				rho_disk = base_disk * max(0.4, floc);
			}

			// Radial inside-out & vertical thin/thick disk gradients
			float rad_blue = smooth_step(0.35 * h_r, 2.8 * h_r, r_cyl);
			float pop_fbm = fbm3(
				nx * 0.65 + 13.7,
				ny * 0.65 - 5.9,
				nz * 0.65 + 29.3,
				noise_seed + 811u
			);

			if (arm_count > 0) {
				float arm_youth = arm_radial_mask * arm_ridge;
				float disk_blue_mix = clamp(
					(0.20 + 0.55 * rad_blue + 0.55 * arm_youth + (pop_fbm - 0.5) * 0.45) * (1.0 - 0.70 * thick_warm),
					0.0,
					1.0
				);
				disk_col = mix(params.col_inter.rgb, params.col_young.rgb, disk_blue_mix);
				disk_col = mix(disk_col, params.col_core.rgb, thick_warm * 0.45);

				if (fbm > 0.68 && arm_ridge > 0.55) {
					float h_mix = smooth_step(0.68, 0.90, fbm) * 0.45;
					sf_col = mix(ob_col, hii_col, h_mix);
				}
			} else {
				float len_mix = clamp(
					(rad_blue * (0.35 + 0.35 * sf_activity) + (pop_fbm - 0.5) * 0.28) * (1.0 - 0.65 * thick_warm),
					0.0,
					1.0
				);
				vec3 target_col = mix(params.col_halo.rgb, params.col_young.rgb, sf_activity);
				disk_col = mix(params.col_inter.rgb, target_col, len_mix);
				disk_col = mix(disk_col, params.col_core.rgb, thick_warm * 0.45);
			}
		}
	}

	// 3. Ferrers (1877) n=2 triaxial bar
	float rho_bar = 0.0;
	float bar_u_sq = 0.0;
	if (has_bar) {
		float bx = (x * params.bar1.x - z * params.bar1.y) * params.bar0.y;
		float bz = (x * params.bar1.y + z * params.bar1.x) * params.bar0.z;
		float by = y * params.bar0.w;
		bar_u_sq = bx * bx + by * by + bz * bz;
		if (bar_u_sq < 1.0) {
			float one_minus = 1.0 - bar_u_sq;
			rho_bar = params.bar0.x * 2.2 * one_minus * one_minus;
		}
	}

	// 4. Giant H II / OB star-forming clumps (Elmegreen et al. 2007)
	float rho_knots = 0.0;
	vec3 knot_em = vec3(0.0);
	for (int k = 0; k < knot_count; k++) {
		ClumpKnot kn = knot_data.knots[k];
		vec3 d = vec3(x, y, z) - kn.pos_inv_two_sigma_sq.xyz;
		float arg = dot(d, d) * kn.pos_inv_two_sigma_sq.w;
		if (arg < 9.0) {
			float w = kn.color_weight.a * exp(-arg);
			rho_knots += w;
			knot_em += w * kn.color_weight.rgb;
		}
	}

	if (rho_knots > 1e-4) {
		float knot_freq = 2.8 / max(is_irregular ? params.irr0.x : h_r, 0.3);
		float knot_turb = 0.42 + 1.05 * ridged_fbm3(x * knot_freq + 2.3, y * knot_freq - 5.1, z * knot_freq + 9.7, noise_seed + 617u);
		rho_knots *= knot_turb;
		knot_em *= knot_turb;
	}

	// 5. Xilouris et al. (1999) midplane dust lane fractured into wispy dark dust veins
	if (!is_irregular && dust_tau > 0.0 && sech_dust > 1e-4) {
		float dust_radial = exp(-r_cyl * inv_dust_hr);
		if (has_disk) {
			dust_radial *= 1.0 - smooth_step(trunc_r * 0.85, trunc_r * 1.15, r_cyl);
		}
		if (dust_radial > 1e-4) {
			float dust_freq = 1.45 / max(h_r * 0.45, 0.3);
			float dust_ridge = ridged_fbm3(x * dust_freq - 6.7, y * dust_freq * 1.6, z * dust_freq + 12.3, noise_seed + 677u);
			dust_density = dust_tau * dust_radial * sech_dust * (0.65 + 1.65 * spiral_shock) * (0.35 + 1.45 * dust_ridge);
		}
	}

	float stars_total = rho_bulge + rho_bar + rho_disk + rho_arm_sf + rho_knots;
	if (stars_total <= 1e-5 && dust_density <= 1e-5) {
		packed_out.pixels[out_idx] = 0u;
		return;
	}

	// Radial metallicity/age gradient + subtle 3D patchiness for bulge / elliptical / BCG
	if (!is_irregular && rho_bulge > 1e-5) {
		float u_grad = smooth_step(0.35, 2.2, bulge_u);
		float pop_freq = 0.85 / max(bulge_re, 0.3);
		float pop_patch = (fbm3(
			x * pop_freq + 19.1,
			y * pop_freq - 7.3,
			z * pop_freq + 31.7,
			noise_seed + 733u
		) - 0.5) * 0.30;
		float t_halo = clamp(u_grad + pop_patch, 0.0, 1.0);
		bulge_col = mix(params.col_core.rgb, params.col_halo.rgb, t_halo);
	}

	vec3 bar_col = params.col_core.rgb;
	if (rho_bar > 1e-5 && arm_count > 0 && bar_u_sq > 0.52) {
		float tip_mix = smooth_step(0.52, 0.96, bar_u_sq) * 0.42 * sf_activity;
		bar_col = mix(params.col_core.rgb, params.col_young.rgb, tip_mix);
	}

	vec3 em = rho_bulge * bulge_col + rho_bar * bar_col + rho_disk * disk_col + rho_arm_sf * sf_col + knot_em;

	// Cardelli, Clayton & Mathis (1989) R_V = 3.1 selective RGB dust reddening
	vec3 transmittance = exp(-dust_density * vec3(0.82, 1.15, 1.62));
	em *= transmittance;

	// Direct tone-map + gamma-2.2 pack using the 128^3 exposure normalization
	float lum_norm = slab_info.norm_info.x;
	const float inv_gamma = 1.0 / 2.2;

	vec3 rgb = em * lum_norm;
	float peak = max(rgb.r, max(rgb.g, rgb.b));
	vec3 enc_rgb = vec3(0.0);
	if (peak > 1e-5) {
		float compressed = peak / (1.0 + 0.35 * peak);
		vec3 mapped = clamp(rgb * (compressed / peak), 0.0, 1.0);
		enc_rgb = pow(mapped, vec3(inv_gamma));
	}

	float enc_a = 0.0;
	if (dust_density > 1e-5) {
		float d_lin = dust_density / 1.8;
		float d_mapped = clamp(d_lin / (1.0 + 0.35 * d_lin), 0.0, 1.0);
		enc_a = pow(d_mapped, inv_gamma);
	}

	packed_out.pixels[out_idx] = packUnorm4x8(vec4(enc_rgb, enc_a));
}
