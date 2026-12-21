shader_type spatial;

render_mode
	unshaded,
	cull_back;

void fragment()
{
	float facing = clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
	float glow = pow(facing, 1.4);
	vec3 core_color = mix(COLOR.rgb, vec3(1.0), 0.35) * 1.25;
	vec3 edge_color = COLOR.rgb * 0.75;
	ALBEDO = mix(edge_color, core_color, glow) * COLOR.a;
}
