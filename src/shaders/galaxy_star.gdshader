shader_type spatial;

render_mode
	unshaded,
	cull_back,
	blend_add,
	depth_draw_never,
	fog_disabled;

uniform float global_alpha = 1.0;
uniform float render_radius = 0.05;
uniform float display_to_pc = 1000.0;

varying float v_profile;
varying float v_abs_mag_v;

void vertex()
{
	v_profile = INSTANCE_CUSTOM.r;
	v_abs_mag_v = INSTANCE_CUSTOM.g;
}

void fragment()
{
	float safe_r = max(render_radius, 0.0001);
	float cam_dist = length(VERTEX);
	float dist_fade = 1.0 - smoothstep(safe_r * 0.55, safe_r, cam_dist);
	float env = COLOR.a * global_alpha * dist_fade;
	if (env <= 0.002)
	{
		discard;
	}

	float dist_pc = max(cam_dist * max(display_to_pc, 1e-4), 1e-4);
	// Pogson (1856) apparent visual magnitude: m_V = M_V + 5 * log10(d_pc / 10)  (5 * log10(2) = 1.50515)
	float app_mag = v_abs_mag_v + 1.50515 * log2(dist_pc * 0.1);
	float clamped_mag = clamp(app_mag, -12.0, 26.0);
	// Stevens (1957) power-law perceptual response (gamma = 0.34) anchored to M_{V,sun} = 4.83 at 10 pc -> 1.0
	// 0.4 * 0.34 / log10(2) = 0.451782
	float radiance = min(exp2(-0.451782 * (clamped_mag - 4.83)), 18.0);
	if (env * radiance <= 0.0025)
	{
		discard;
	}

	float facing = clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
	float edge_env = smoothstep(0.04, 0.30, facing);
	float hot_lift = smoothstep(1.2, 12.0, radiance);
	float alpha_rad = min(radiance, 1.0);

	// Preserve peak spectral chromaticity in the radiating corona instead of washing out to white
	vec3 base_col = max(COLOR.rgb, vec3(0.0));
	float luma = dot(base_col, vec3(0.2126, 0.7152, 0.0722));
	float base_peak = max(base_col.r, max(base_col.g, max(base_col.b, 1e-4)));
	vec3 sat_col = max(mix(vec3(luma), base_col, 1.28), vec3(0.0));
	float sat_peak = max(sat_col.r, max(sat_col.g, max(sat_col.b, 1e-4)));
	vec3 halo_col = sat_col * (base_peak / sat_peak);

	if (v_profile > 2.5)
	{
		// Black hole: dark event horizon silhouette + tight hot amber accretion rim
		float rim = (1.0 - smoothstep(0.36, 0.68, facing)) * smoothstep(0.12, 0.38, facing) * edge_env;
		ALBEDO = halo_col * (rim * 2.2 * radiance * env);
		ALPHA = clamp(rim * alpha_rad * env, 0.0, 1.0);
	}
	else if (v_profile > 1.5)
	{
		// Compact remnant (White Dwarf / Neutron Star): tight core + pure-hue corona
		float core = pow(facing, 7.5);
		float halo = (pow(facing, 2.4) * 0.48 + pow(facing, 1.25) * 0.18) * edge_env;
		vec3 core_col = mix(base_col, mix(base_col, vec3(1.0), 0.32 * hot_lift), core * 0.55);
		ALBEDO = (core_col * (core * 1.90) + halo_col * halo) * (radiance * env);
		ALPHA = clamp((core + halo) * alpha_rad * env, 0.0, 1.0);
	}
	else if (v_profile > 0.5)
	{
		// Giant / Supergiant: incandescent spectral core with prominent radiating corona
		float core = pow(facing, 4.5);
		float halo = (pow(facing, 2.0) * 0.65 + pow(facing, 1.05) * 0.32) * edge_env;
		vec3 core_col = mix(base_col, mix(base_col, vec3(1.0), 0.28 * hot_lift), core * 0.55);
		ALBEDO = (core_col * (core * 1.65) + halo_col * halo) * (radiance * env);
		ALPHA = clamp((core * 0.85 + halo * 0.55) * alpha_rad * env, 0.0, 1.0);
	}
	else
	{
		// Main Sequence / Protostar / Brown Dwarf: crisp pinpoint core + clear spectral halo
		float core = pow(facing, 5.8);
		float halo = (pow(facing, 2.3) * 0.52 + pow(facing, 1.15) * 0.20) * edge_env;
		vec3 core_col = mix(base_col, mix(base_col, vec3(1.0), 0.28 * hot_lift), core * 0.55);
		ALBEDO = (core_col * (core * 1.55) + halo_col * halo) * (radiance * env);
		ALPHA = clamp((core * 0.80 + halo * 0.48) * alpha_rad * env, 0.0, 1.0);
	}
}
