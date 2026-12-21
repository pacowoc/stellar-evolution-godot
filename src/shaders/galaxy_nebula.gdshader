shader_type spatial;

render_mode
	unshaded,
	cull_back,
	blend_mix,
	depth_draw_never,
	fog_disabled;

uniform float global_alpha = 1.0;

varying vec3 v_local_pos;
varying float v_nebula_type;
varying float v_phase;

float hash31(vec3 p)
{
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

float noise3(vec3 p)
{
	vec3 i = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);

	float n000 = hash31(i + vec3(0.0, 0.0, 0.0));
	float n100 = hash31(i + vec3(1.0, 0.0, 0.0));
	float n010 = hash31(i + vec3(0.0, 1.0, 0.0));
	float n110 = hash31(i + vec3(1.0, 1.0, 0.0));
	float n001 = hash31(i + vec3(0.0, 0.0, 1.0));
	float n101 = hash31(i + vec3(1.0, 0.0, 1.0));
	float n011 = hash31(i + vec3(0.0, 1.0, 1.0));
	float n111 = hash31(i + vec3(1.0, 1.0, 1.0));

	float nx00 = mix(n000, n100, f.x);
	float nx10 = mix(n010, n110, f.x);
	float nx01 = mix(n001, n101, f.x);
	float nx11 = mix(n011, n111, f.x);
	float nxy0 = mix(nx00, nx10, f.y);
	float nxy1 = mix(nx01, nx11, f.y);
	return mix(nxy0, nxy1, f.z);
}

float fbm2(vec3 p)
{
	return 0.65 * noise3(p) + 0.35 * noise3(p * 2.13 + vec3(5.2, 1.9, 8.3));
}

void vertex()
{
	v_local_pos = VERTEX;
	v_nebula_type = INSTANCE_CUSTOM.r;
	v_phase = INSTANCE_CUSTOM.g;
}

void fragment()
{
	float base_a = COLOR.a * global_alpha;
	if (base_a <= 0.002)
	{
		discard;
	}

	float facing = clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
	float n = fbm2(v_local_pos * 4.2 + vec3(v_phase, v_phase * 0.6, v_phase * 1.3));
	vec3 col = COLOR.rgb;
	float alpha = 0.0;

	if (v_nebula_type < 0.5)
	{
		// Emission Nebula (H II): billowing ionized cloud with warm pink-white core highlight
		float cloud = pow(facing, 1.25) * (0.45 + 0.85 * n);
		alpha = cloud * 0.78 * base_a;
		col = mix(col, vec3(1.0, 0.78, 0.90), pow(facing, 2.8) * 0.30);
	}
	else if (v_nebula_type < 1.5)
	{
		// Dark Nebula: clumpy dusty molecular absorption cloud with subtle warm rim
		float body = pow(facing, 1.15) * smoothstep(0.28, 0.82, n);
		float rim = (1.0 - smoothstep(0.32, 0.72, facing)) * smoothstep(0.05, 0.35, facing) * 0.35;
		alpha = (body * 0.85 + rim) * base_a;
		col = mix(col * 0.45, col * 1.15, rim);
	}
	else if (v_nebula_type < 2.5)
	{
		// Reflection Nebula: wispy dust-scattered blue cloud with cool blue-white core glow
		float cloud = pow(facing, 1.35) * (0.40 + 0.85 * n);
		alpha = cloud * 0.72 * base_a;
		col = mix(col, vec3(0.80, 0.92, 1.0), pow(facing, 2.6) * 0.32);
	}
	else if (v_nebula_type < 3.5)
	{
		// Planetary Nebula: crisp ionized teal-emerald shell with soft interior glow
		float shell = (1.0 - smoothstep(0.50, 0.88, facing)) * smoothstep(0.08, 0.48, facing);
		float inner = pow(facing, 2.2) * 0.28;
		alpha = (shell * 0.95 + inner) * (0.75 + 0.35 * n) * base_a;
	}
	else
	{
		// Supernova Remnant: thin filamentary shock shell (Sedov-Taylor)
		float shell = (1.0 - smoothstep(0.45, 0.90, facing)) * smoothstep(0.06, 0.45, facing);
		alpha = shell * (0.55 + 0.75 * n) * base_a;
		col = mix(col, vec3(0.45, 0.80, 1.0), smoothstep(0.55, 0.90, n) * 0.35);
	}

	if (alpha <= 0.002)
	{
		discard;
	}

	ALBEDO = col;
	ALPHA = clamp(alpha, 0.0, 0.85);
}
