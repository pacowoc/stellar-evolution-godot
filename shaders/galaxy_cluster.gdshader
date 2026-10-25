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

uniform float solid_alpha = 0.4;

uniform float distance_fade_strength = 1.0;

uniform float distance_fade_max = 6.0;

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

	// View-space distance from camera lens
	float cam_dist = length(VERTEX);

	// Aggressive inverse squared falloff: 1 / (1 + k * d^2)
	float inv_sq = 1.0 / (1.0 + distance_fade_strength * cam_dist * cam_dist);

	// Smoothly scale to 0 as distance approaches despawn distance (e.g. 6.0) to eliminate popping
	float max_dist = max(distance_fade_max, 0.001);
	float normalized_d = clamp(cam_dist / max_dist, 0.0, 1.0);
	float cutoff = 1.0 - normalized_d * normalized_d;

	float alpha_fade = inv_sq * cutoff;

	ALPHA = solid_alpha * alpha_fade;
}
