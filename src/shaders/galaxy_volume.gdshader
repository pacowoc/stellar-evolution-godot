shader_type fog;

uniform sampler3D density_volume : filter_linear, repeat_disable;
uniform float star_density_scale = 0.08;
uniform float dust_density_scale = 2.6;
uniform float emission_scale = 2.6;
uniform float edge_fade = 0.05;
uniform float halo_knee = 0.14;
uniform float halo_floor = 0.04;

void fog()
{
	vec4 v = texture(density_volume, UVW);

	vec3 dist_to_edge = min(UVW, 1.0 - UVW);
	float min_edge = min(dist_to_edge.x, min(dist_to_edge.y, dist_to_edge.z));
	float edge_mask = smoothstep(0.0, max(edge_fade, 0.001), min_edge);

	// RGB = gamma-2.2 optically-thin stellar emission; A = gamma-2.2 dust optical depth
	vec3 star_em = pow(v.rgb, vec3(2.2)) * edge_mask;
	float star_lum = max(star_em.r, max(star_em.g, star_em.b));
	float halo_atten = mix(halo_floor, 1.0, smoothstep(0.0, max(halo_knee, 0.001), star_lum));

	float dust_d = pow(v.a, 2.2) * edge_mask;

	// Starlight is nearly optically thin; dust creates real dark absorption silhouettes
	DENSITY = dust_d * dust_density_scale + star_lum * halo_atten * star_density_scale;
	ALBEDO = vec3(0.02, 0.015, 0.012);
	EMISSION = star_em * halo_atten * emission_scale;
}
