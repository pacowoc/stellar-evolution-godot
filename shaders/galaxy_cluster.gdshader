shader_type spatial;

render_mode
	unshaded,
	cull_disabled,
	blend_mix,
	depth_draw_always;


// ============================================================
// Uniforms
// ============================================================

uniform vec3 base_color : source_color = vec3(
	1.0,
	0.75,
	0.45
);

uniform float emission_multiplier = 5.0;

uniform float solid_alpha = 0.35;

varying vec3 local_position;

void vertex()
{
	local_position = VERTEX;
}

void fragment()
{
	// SphereMesh radius is 1. 
	float r = length(local_position);

	float falloff = 1.0 - clamp(r, 0.0, 1.0);

	falloff = pow(
		falloff,
		2.5
	);

	float brightness =
		falloff *
		emission_multiplier;

	ALBEDO = COLOR.rgb;

	EMISSION = base_color * brightness;

	ALPHA = solid_alpha;
}
