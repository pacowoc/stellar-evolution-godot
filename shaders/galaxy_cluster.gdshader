shader_type spatial;

render_mode
	unshaded,
	cull_back,
	blend_mix,
	depth_draw_never;


// ============================================================
// Uniforms
// ============================================================

uniform vec3 base_color : source_color = vec3(
	1.0,
	1.0,
	1.0
);

uniform float emission_multiplier = 5.0;

uniform float solid_alpha = 0.05;

uniform float distance_fade_strength = 1.0;

uniform float distance_fade_max = 6.0;

varying vec3 local_position;

void vertex()
{
	local_position = VERTEX;
}

void fragment()
{
	if (COLOR.a <= 0.001)
	{
		discard;
	}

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

	ALPHA = COLOR.a;
}
