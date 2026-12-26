shader_type spatial;
// One shader for the things on the range. kind: 0 ribbed steel (shipping containers), 1 concrete, 2 timber, 3 sandbag cloth.
uniform int kind = 1;
uniform vec3 tint : source_color = vec3(0.5);
uniform float damage = 0.0;
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
float fbm(vec2 p) { return noise(p) * 0.55 + noise(p * 2.7) * 0.3 + noise(p * 9.0) * 0.15; }
varying vec3 local;
varying vec3 facing;
void vertex() { local = VERTEX; facing = NORMAL; }
void fragment() {
	// Lay a flat pattern on whichever face this is.
	vec3 a = abs(facing);
	vec2 p = a.y > 0.5 ? local.xz : (a.x > 0.5 ? local.zy : local.xy);
	float grime = fbm(p * 1.4);
	vec3 colour = tint;
	float rough = 0.8;
	float metal = 0.0;
	vec2 bump = vec2(0.0);
	if (kind == 0) {
		// Ribs run up the walls. Rust gathers low down and along the seams.
		float rib = sin(p.x * 21.0);
		bump.x = a.y > 0.5 ? 0.0 : cos(p.x * 21.0) * 0.45;
		float rust = smoothstep(0.62, 0.9, fbm(p * vec2(1.6, 0.5) + 3.0) + (0.5 - p.y) * 0.1);
		colour = tint * (0.82 + 0.18 * rib) * (0.75 + 0.4 * grime);
		colour = mix(colour, vec3(0.27, 0.13, 0.07), rust * 0.6);
		rough = mix(0.5, 0.9, rust); metal = mix(0.6, 0.1, rust);
	} else if (kind == 1) {
		float pit = smoothstep(0.55, 0.9, noise(p * 55.0));
		colour = tint * (0.8 + 0.3 * grime) * (1.0 - pit * 0.12);
		colour = mix(colour, colour * 0.6, smoothstep(0.35, 0.0, p.y + 0.5 + noise(p * 3.0) * 0.2) * 0.5);
		rough = 0.9; bump = vec2(noise(p * 40.0) - 0.5, noise(p * 40.0 + 5.0) - 0.5) * 0.5;
	} else if (kind == 2) {
		// Planks with grain, gaps between them and a frame round the edge.
		float plank = fract(p.y * 5.5);
		float gap = smoothstep(0.0, 0.05, plank) * smoothstep(1.0, 0.95, plank);
		float grain = noise(vec2(p.x * 3.0, p.y * 60.0 + floor(p.y * 5.5) * 13.0));
		colour = tint * (0.7 + 0.45 * grain) * (0.75 + 0.3 * grime) * mix(0.35, 1.0, gap);
		rough = 0.85; bump.y = (grain - 0.5) * 0.6;
	} else {
		// Woven sacking.
		float weave = sin(p.x * 240.0) * sin(p.y * 240.0);
		colour = tint * (0.85 + 0.12 * weave) * (0.7 + 0.5 * grime);
		rough = 0.95; bump = vec2(weave) * 0.2;
	}
	// Bullet damage: scorched and chipped.
	float chipped = damage * smoothstep(0.35, 0.7, noise(p * 7.0 + 11.0));
	colour = mix(colour, vec3(0.06, 0.055, 0.05), chipped * 0.85);
	ALBEDO = colour; ROUGHNESS = rough; METALLIC = metal;
	NORMAL_MAP = vec3(0.5 + bump.x * 0.5, 0.5 + bump.y * 0.5, 1.0);
}
