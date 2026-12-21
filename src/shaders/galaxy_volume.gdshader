shader_type fog;

uniform sampler3D density_volume : filter_linear, repeat_disable;
uniform float star_density_scale = 0.08;
uniform float dust_density_scale = 2.6;
uniform float emission_scale = 1.3;
uniform float edge_fade = 0.05;
uniform float halo_knee = 0.14;
uniform float halo_floor = 0.04;
uniform float volume_resolution = 128.0;
uniform float voxel_sharpness = 0.0;
uniform vec3 camera_world_pos = vec3(0.0, 0.0, 26.0);
uniform float near_fade_inner = 0.01;
uniform float near_fade_outer = 0.02;
uniform float near_fade_min = 1.0;

void fog()
{
	float res = max(volume_resolution, 1.0);
	float sharp = clamp(voxel_sharpness, 0.0, 1.0);
	vec3 sample_uvw = UVW;
	if (sharp > 0.001)
	{
		// Narrow the inter-voxel trilinear blend zone at higher resolutions without hard aliasing
		vec3 tc = UVW * res - 0.5;
		vec3 base_tc = floor(tc);
		vec3 f = fract(tc);
		float half_zone = mix(0.5, 0.06, sharp);
		vec3 f_sharp = clamp((f - (0.5 - half_zone)) / max(2.0 * half_zone, 1e-4), 0.0, 1.0);
		sample_uvw = (base_tc + f_sharp + 0.5) / res;
	}

	vec4 v = texture(density_volume, sample_uvw);

	vec3 dist_to_edge = min(UVW, 1.0 - UVW);
	float min_edge = min(dist_to_edge.x, min(dist_to_edge.y, dist_to_edge.z));
	float edge_mask = smoothstep(0.0, max(edge_fade, 0.001), min_edge);

	// RGB = gamma-2.2 optically-thin stellar emission; A = gamma-2.2 dust optical depth
	vec3 star_em = pow(v.rgb, vec3(2.2)) * edge_mask;
	float star_lum = max(star_em.r, max(star_em.g, star_em.b));
	float halo_atten = mix(halo_floor, 1.0, smoothstep(0.0, max(halo_knee, 0.001), star_lum));

	float dust_d = pow(v.a, 2.2) * edge_mask;

	// Fade only the active star-generated bubble around the camera; distant regions stay full brightness
	float cam_dist = distance(WORLD_POSITION, camera_world_pos);
	float dist_t = smoothstep(near_fade_inner, max(near_fade_outer, near_fade_inner + 0.0001), cam_dist);
	float fade = mix(clamp(near_fade_min, 0.0, 1.0), 1.0, dist_t);
	DENSITY = (dust_d * dust_density_scale + star_lum * halo_atten * star_density_scale) * fade;
	ALBEDO = vec3(0.02, 0.015, 0.012);
	EMISSION = star_em * halo_atten * emission_scale * fade;
}
