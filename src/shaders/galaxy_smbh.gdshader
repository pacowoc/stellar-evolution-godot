shader_type spatial;

render_mode
	unshaded,
	cull_front,
	blend_mix,
	depth_draw_never,
	fog_disabled;

uniform float global_alpha = 1.0;
uniform float spin = 0.8;
uniform float disk_intensity = 1.4;
uniform float has_jet = 0.0;
uniform vec4 disk_inner_color : source_color = vec4(1.0, 0.88, 0.62, 1.0);
uniform vec4 disk_outer_color : source_color = vec4(0.85, 0.28, 0.08, 1.0);

varying vec3 v_local_pos;
varying vec3 v_cam_local;

float hash21(vec2 p)
{
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise2(vec2 p)
{
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm_swirl(float r, float angle, float t)
{
	float shear = 1.6 / max(r, 0.12);
	float a1 = angle + t * shear * 0.25 + r * 14.0;
	float a2 = angle * 2.0 - t * shear * 0.15 + r * 26.0;
	float n1 = noise2(vec2(r * 16.0, a1 * 0.9));
	float n2 = noise2(vec2(r * 32.0 + 4.1, a2 * 0.6));
	return 0.62 * n1 + 0.38 * n2;
}

void vertex()
{
	v_local_pos = VERTEX;
	v_cam_local = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
}

void fragment()
{
	if (global_alpha <= 0.002)
	{
		discard;
	}

	vec3 ro = v_cam_local;
	vec3 rd = normalize(v_local_pos - ro);
	float t_ca = dot(-ro, rd);
	if (t_ca <= 0.0)
	{
		discard;
	}

	vec3 closest = ro + rd * t_ca;
	float b = length(closest);
	if (b >= 0.5)
	{
		discard;
	}

	float r_sh = 0.105;
	float r_in = mix(0.155, 0.120, clamp(spin, 0.0, 0.998));
	float r_out = 0.44;
	float t_anim = TIME * mix(0.6, 1.35, clamp(spin, 0.0, 0.998));

	// Event horizon shadow core
	float shadow_alpha = 1.0 - smoothstep(r_sh - 0.008, r_sh + 0.006, b);

	// Razor-sharp gravitationally lensed photon ring just outside r_sh
	float ring_dist = abs(b - (r_sh + 0.008));
	float photon_ring = exp(-ring_dist * ring_dist / 0.00018) * (0.95 + 0.45 * spin);

	// Analytic equatorial accretion disk intersection (y = 0 plane)
	vec3 disk_col = vec3(0.0);
	float disk_alpha = 0.0;
	if (abs(rd.y) > 0.0004)
	{
		float t_disk = -ro.y / rd.y;
		if (t_disk > 0.0)
		{
			vec3 hit = ro + rd * t_disk;
			float r_d = length(hit.xz);
			if (r_d > r_in * 0.85 && r_d < r_out)
			{
				// Front side always visible; back side only visible outside the shadow core
				bool in_front = t_disk < t_ca;
				float occ = in_front ? 1.0 : smoothstep(r_sh - 0.005, r_sh + 0.015, b);

				float rad_t = clamp((r_d - r_in) / max(r_out - r_in, 0.01), 0.0, 1.0);
				float edge_in = smoothstep(r_in * 0.85, r_in + 0.025, r_d);
				float edge_out = 1.0 - smoothstep(r_out * 0.62, r_out, r_d);
				float angle = atan(hit.z, hit.x);
				float swirl = fbm_swirl(r_d, angle, t_anim);

				// Relativistic Doppler beaming for prograde orbital velocity
				vec3 tangent = normalize(vec3(-hit.z, 0.0, hit.x));
				float doppler = clamp(1.0 + 0.55 * dot(tangent, -rd), 0.42, 1.68);

				float profile = edge_in * edge_out * (0.38 + 0.92 * swirl) * occ;
				vec3 col = mix(disk_inner_color.rgb, disk_outer_color.rgb, pow(rad_t, 0.65));
				disk_col += col * (profile * doppler * disk_intensity);
				disk_alpha = max(disk_alpha, clamp(profile * 0.95, 0.0, 0.98));
			}
		}
	}

	// Gravitationally lensed back-side disk arches bending over/under the shadow core
	float arch_inner = r_sh + 0.004;
	float arch_outer = r_sh + 0.145;
	float arch_band = smoothstep(arch_inner - 0.010, arch_inner + 0.016, b)
		* (1.0 - smoothstep(arch_inner + 0.04, arch_outer, b));
	float perp_y = abs(closest.y);
	float arch_polar = smoothstep(0.02, 0.11, perp_y / max(b, 0.001));
	float edge_on_weight = clamp(1.0 - abs(rd.y) * 1.15, 0.0, 1.0);
	float arch_swirl = fbm_swirl(b, atan(closest.y, closest.x), t_anim * 0.8);
	float arch_mask = arch_band * arch_polar * edge_on_weight * (0.45 + 0.70 * arch_swirl);
	vec3 arch_col = mix(disk_inner_color.rgb, disk_outer_color.rgb, clamp((b - arch_inner) / max(arch_outer - arch_inner, 0.01), 0.0, 1.0));
	disk_col += arch_col * (arch_mask * disk_intensity * 0.72);
	disk_alpha = max(disk_alpha, clamp(arch_mask * 0.75, 0.0, 0.85));

	// Optional collimated polar Blandford-Znajek relativistic jets
	vec3 jet_col = vec3(0.0);
	float jet_alpha = 0.0;
	if (has_jet > 0.5)
	{
		float axis_y = abs(closest.y);
		float jet_r = length(closest.xz);
		float jet_width = 0.014 + 0.042 * axis_y;
		float radial_falloff = exp(-(jet_r * jet_r) / max(jet_width * jet_width, 1e-5));
		float axial_mask = smoothstep(r_sh * 0.9, r_sh + 0.05, axis_y) * (1.0 - smoothstep(0.28, 0.49, axis_y));
		float jet_flicker = 0.72 + 0.28 * noise2(vec2(axis_y * 18.0 - TIME * 2.2, jet_r * 20.0));
		float jm = radial_falloff * axial_mask * jet_flicker;
		jet_col = vec3(0.42, 0.74, 1.00) * (jm * 1.45);
		jet_alpha = clamp(jm * 0.85, 0.0, 0.9);
	}

	vec3 ring_col = mix(disk_inner_color.rgb, vec3(1.0), 0.55) * (photon_ring * disk_intensity * 0.95);
	float out_alpha = max(shadow_alpha, max(disk_alpha, max(jet_alpha, clamp(photon_ring, 0.0, 1.0)))) * global_alpha;
	if (out_alpha <= 0.002)
	{
		discard;
	}

	// Composite emission over pitch-black shadow core
	vec3 base_col = disk_col + ring_col + jet_col;
	vec3 final_col = mix(base_col, ring_col * 0.85, shadow_alpha * (1.0 - clamp(disk_alpha * 0.65, 0.0, 0.75)));

	ALBEDO = final_col;
	ALPHA = clamp(out_alpha, 0.0, 1.0);
}
