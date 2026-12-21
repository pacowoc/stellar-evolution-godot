shader_type spatial;

render_mode
	unshaded,
	cull_back,
	blend_add,
	depth_draw_never,
	fog_disabled;

uniform float global_alpha = 1.0;
uniform float render_radius = 0.05;

varying float v_profile;

void vertex()
{
	v_profile = INSTANCE_CUSTOM.r;
}

void fragment()
{
	float safe_r = max(render_radius, 0.0001);
	float cam_dist = length(VERTEX);
	float dist_fade = 1.0 - smoothstep(safe_r * 0.55, safe_r, cam_dist);
	float a = COLOR.a * global_alpha * dist_fade;
	if (a <= 0.002)
	{
		discard;
	}

	float facing = clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);

	if (v_profile > 2.5)
	{
		// Black hole: dark event horizon silhouette + tight warm accretion rim
		float rim = (1.0 - smoothstep(0.36, 0.68, facing)) * smoothstep(0.12, 0.38, facing);
		ALBEDO = COLOR.rgb * (rim * 1.45 * a);
		ALPHA = clamp(rim * a, 0.0, 1.0);
	}
	else if (v_profile > 1.5)
	{
		// Compact remnant (White Dwarf / Neutron Star): razor-sharp glowing pinpoint
		float core = pow(facing, 6.0);
		float halo = pow(facing, 2.4) * 0.25;
		vec3 col = mix(COLOR.rgb, vec3(1.0), core * 0.78);
		ALBEDO = col * (core * 2.5 + halo) * a;
		ALPHA = clamp((core + halo) * a, 0.0, 1.0);
	}
	else if (v_profile > 0.5)
	{
		// Giant / Supergiant: bright pinpoint core with compact luminous corona
		float core = pow(facing, 3.6);
		float halo = pow(facing, 1.5) * 0.38;
		vec3 col = mix(COLOR.rgb, vec3(1.0), core * 0.55);
		ALBEDO = col * (core * 2.0 + halo) * a;
		ALPHA = clamp((core * 0.85 + halo * 0.50) * a, 0.0, 1.0);
	}
	else
	{
		// Main Sequence / Protostar / Brown Dwarf: crisp stellar pinpoint
		float core = pow(facing, 4.5);
		float halo = pow(facing, 2.0) * 0.30;
		vec3 col = mix(COLOR.rgb, vec3(1.0), core * 0.50);
		ALBEDO = col * (core * 1.7 + halo) * a;
		ALPHA = clamp((core * 0.78 + halo * 0.42) * a, 0.0, 1.0);
	}
}
