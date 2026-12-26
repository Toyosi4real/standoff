shader_type spatial;
// A poured concrete pad with worn paint, set in gravel.
uniform vec2 pad = vec2(13.0, 8.2);
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
float fbm(vec2 p) { return noise(p) * 0.5 + noise(p * 2.3) * 0.28 + noise(p * 7.1) * 0.14 + noise(p * 23.0) * 0.08; }
varying vec3 world;
void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	vec2 p = world.xz;
	float on_pad = step(abs(p.x), pad.x) * step(abs(p.y), pad.y);
	float grain = fbm(p * 1.3);
	float stain = smoothstep(0.45, 0.75, fbm(p * 0.35 + 7.0));
	vec2 slab = abs(fract(p / 4.0) - 0.5);
	float joint = smoothstep(0.494, 0.5, max(slab.x, slab.y));
	float crack = smoothstep(0.03, 0.0, abs(noise(p * 0.9) - 0.5)) * smoothstep(0.55, 0.8, noise(p * 0.21 + 3.0));
	vec3 concrete = mix(vec3(0.42, 0.41, 0.39), vec3(0.56, 0.55, 0.52), grain);
	concrete = mix(concrete, concrete * 0.72, stain);
	concrete *= 1.0 - joint * 0.45 - crack * 0.4;
	// Paint: a solid centre line and a firing line each side, both scuffed.
	float scuff = smoothstep(0.25, 0.6, fbm(p * 3.0));
	float centre = (1.0 - smoothstep(0.05, 0.07, abs(p.x))) * scuff;
	float lines = (1.0 - smoothstep(0.04, 0.06, abs(abs(p.x) - 3.0))) * scuff * 0.8;
	concrete = mix(concrete, vec3(0.78, 0.62, 0.12), centre);
	concrete = mix(concrete, vec3(0.8, 0.8, 0.76), lines);
	vec3 gravel = mix(vec3(0.3, 0.27, 0.22), vec3(0.47, 0.43, 0.36), noise(p * 14.0)) * (0.8 + 0.3 * fbm(p * 0.6));
	ALBEDO = mix(gravel, concrete, on_pad);
	ROUGHNESS = mix(0.97, mix(0.78, 0.92, grain), on_pad);
	NORMAL_MAP = vec3(0.5 + (noise(p * 30.0) - 0.5) * 0.25, 0.5 + (noise(p * 30.0 + 9.0) - 0.5) * 0.25, 1.0);
	NORMAL_MAP_DEPTH = mix(1.2, 0.35, on_pad);
}
