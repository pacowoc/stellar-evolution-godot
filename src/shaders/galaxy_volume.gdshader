shader_type spatial;

render_mode
	unshaded,
	cull_front,
	blend_add,
	depth_draw_never,
	fog_disabled;

uniform sampler3D density_volume : filter_linear, repeat_disable;
uniform float star_density_scale = 0.08;
uniform float dust_density_scale = 2.6;
uniform float emission_scale = 1.3;
uniform float edge_fade = 0.05;
uniform float halo_knee = 0.14;
uniform float halo_floor = 0.04;
uniform float volume_resolution = 128.0;
uniform float voxel_sharpness = 0.0;
uniform vec3 box_size_ref = vec3(22.0, 2.4, 22.0);
uniform float world_scale = 100.0;
uniform float near_fade_inner = 1.0;
uniform float near_fade_outer = 2.0;
uniform float near_fade_min = 1.0;
uniform float interior_emission_scale = 1.0;
uniform float interior_density_scale = 1.0;

varying vec3 v_local_pos;
varying vec3 v_cam_local;

float ign(vec2 p)
{
	return fract(52.9829189 * fract(dot(p, vec2(0.06711056, 0.00583715))));
}

void vertex()
{
	v_local_pos = VERTEX;
	v_cam_local = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
}

void fragment()
{
	vec3 ro = v_cam_local;
	vec3 rd = normalize(v_local_pos - v_cam_local);

	// Zero-safe ray-AABB intersection in unit cube [-0.5, +0.5]^3
	vec3 safe_rd = vec3(
		abs(rd.x) < 1e-6 ? (rd.x < 0.0 ? -1e-6 : 1e-6) : rd.x,
		abs(rd.y) < 1e-6 ? (rd.y < 0.0 ? -1e-6 : 1e-6) : rd.y,
		abs(rd.z) < 1e-6 ? (rd.z < 0.0 ? -1e-6 : 1e-6) : rd.z
	);
	vec3 inv_rd = 1.0 / safe_rd;
	vec3 t0 = (-vec3(0.5) - ro) * inv_rd;
	vec3 t1 = (vec3(0.5) - ro) * inv_rd;
	vec3 tmin_v = min(t0, t1);
	vec3 tmax_v = max(t0, t1);
	float t_enter = max(max(tmin_v.x, tmin_v.y), tmin_v.z);
	float t_exit = min(min(tmax_v.x, tmax_v.y), tmax_v.z);

	t_enter = max(t_enter, 0.0);
	if (t_exit <= t_enter)
	{
		discard;
	}

	float ref_per_local = length(rd * box_size_ref);
	float world_per_local = ref_per_local * world_scale;

	float n_min = clamp(near_fade_min, 0.0, 1.0);
	if (n_min <= 0.0001)
	{
		t_enter = max(t_enter, near_fade_inner / max(world_per_local, 1e-6));
	}
	if (t_exit <= t_enter)
	{
		discard;
	}

	float seg_len_local = t_exit - t_enter;
	float seg_len_ref = seg_len_local * ref_per_local;
	int steps = clamp(int(ceil(seg_len_ref * 10.0)), 48, 192);
	float dt_local = seg_len_local / float(steps);
	float ds_ref = dt_local * ref_per_local;

	float jitter = ign(FRAGCOORD.xy);
	float t = t_enter + dt_local * jitter;

	float res = max(volume_resolution, 1.0);
	float sharp = clamp(voxel_sharpness, 0.0, 1.0);
	float half_zone = mix(0.5, 0.06, sharp);
	float inv_zone = 1.0 / max(2.0 * half_zone, 1e-4);
	float inv_edge = max(edge_fade, 0.001);
	float inv_knee = max(halo_knee, 0.001);
	float n_outer = max(near_fade_outer, near_fade_inner + 0.0001);

	vec3 accum = vec3(0.0);
	float transmittance = 1.0;

	for (int i = 0; i < steps; i++)
	{
		vec3 uvw = ro + rd * t + vec3(0.5);
		vec3 sample_uvw = uvw;
		if (sharp > 0.001)
		{
			// Narrow the inter-voxel trilinear blend zone at higher resolutions without hard aliasing
			vec3 tc = uvw * res - 0.5;
			vec3 base_tc = floor(tc);
			vec3 f = fract(tc);
			vec3 f_sharp = clamp((f - (0.5 - half_zone)) * inv_zone, 0.0, 1.0);
			sample_uvw = (base_tc + f_sharp + 0.5) / res;
		}

		vec4 v = texture(density_volume, sample_uvw);

		vec3 dist_to_edge = min(uvw, 1.0 - uvw);
		float min_edge = min(dist_to_edge.x, min(dist_to_edge.y, dist_to_edge.z));
		float edge_mask = smoothstep(0.0, inv_edge, min_edge);

		// RGB = gamma-2.2 optically-thin stellar emission; A = gamma-2.2 dust optical depth
		vec3 star_em = pow(v.rgb, vec3(2.2)) * edge_mask;
		float star_lum = max(star_em.r, max(star_em.g, star_em.b));
		float halo_atten = mix(halo_floor, 1.0, smoothstep(0.0, inv_knee, star_lum));
		float dust_d = pow(v.a, 2.2) * edge_mask;

		// Fade only the active star-generated bubble around the camera; distant regions stay full brightness
		float cam_dist_world = t * world_per_local;
		float dist_t = smoothstep(near_fade_inner, n_outer, cam_dist_world);
		float fade = mix(n_min, 1.0, dist_t);

		float dens = (dust_d * dust_density_scale + star_lum * halo_atten * star_density_scale) * fade * interior_density_scale;
		vec3 em = star_em * halo_atten * emission_scale * fade * interior_emission_scale;

		// Analytical Beer-Lambert step in reference box space (zero division by density)
		float step_t = exp(-dens * ds_ref);
		accum += transmittance * em * (1.0 - step_t);
		transmittance *= step_t;

		if (transmittance < 0.004)
		{
			break;
		}
		t += dt_local;
	}

	if (max(accum.r, max(accum.g, accum.b)) <= 0.0005)
	{
		discard;
	}

	ALBEDO = accum;
	ALPHA = 1.0;
}
