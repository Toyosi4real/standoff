shader_type spatial;
// The base bodies come unclothed. This dresses them: a combat shirt, trousers and boots,
// with an armoured vest over the chest when the fighter carries plates.
// The regions are baked into the vertex colours from the bone weights:
// red = bare skin, green = legs, blue = feet, alpha = chest.
uniform sampler2D skin : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D normal_map : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D rough_map : hint_roughness_g, filter_linear_mipmap;
uniform vec3 shirt : source_color = vec3(0.2, 0.23, 0.16);
uniform vec3 trousers : source_color = vec3(0.13, 0.13, 0.12);
uniform vec3 boots : source_color = vec3(0.05, 0.045, 0.04);
uniform vec3 vest : source_color = vec3(0.09, 0.1, 0.08);
uniform float plates = 0.0;
uniform float flash = 0.0;

float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }

void fragment() {
	vec3 tex = texture(skin, UV).rgb;
	float bare = smoothstep(0.4, 0.6, COLOR.r);
	float legs = smoothstep(0.4, 0.6, COLOR.g);
	float feet = smoothstep(0.4, 0.6, COLOR.b);
	float chest = smoothstep(0.45, 0.6, COLOR.a) * step(0.5, plates);
	// Woven cloth: a fine thread pattern, and larger patches where it has faded.
	float thread = 0.9 + 0.1 * sin(UV.x * 1400.0) * sin(UV.y * 1400.0);
	float wear = 0.82 + 0.3 * noise(UV * 26.0);
	vec3 cloth = mix(shirt, trousers, legs) * thread * wear;
	cloth = mix(cloth, boots * (0.8 + 0.4 * noise(UV * 60.0)), feet);
	// The vest: heavy nylon with rows of webbing.
	float webbing = smoothstep(0.42, 0.5, abs(fract(UV.y * 34.0) - 0.5));
	cloth = mix(cloth, vest * (0.85 + 0.3 * noise(UV * 90.0)) * (1.0 - webbing * 0.35), chest);
	ALBEDO = mix(cloth, tex, bare) + vec3(flash);
	ROUGHNESS = mix(mix(0.88, 0.55, feet), texture(rough_map, UV).g, bare);
	METALLIC = 0.0;
	NORMAL_MAP = texture(normal_map, UV).rgb;
	NORMAL_MAP_DEPTH = mix(0.35, 1.0, bare);
}
