uniform sampler2D scene, normalMap, surfaceDepth, waterDepth, reflection;
uniform sampler2D waterPigment, waterSlope;
uniform mat3 rays;
uniform vec2 nearFar;
uniform float focalPixels;
in vec2 uv;
out vec4 colour;

vec3 direction(vec2 at) { return rays * vec3(at * 2.0 - 1.0, 1.0); }
float depth(float z) {
    return (nearFar.x * nearFar.y) / (nearFar.y * (1.0 - z) + nearFar.x * z);
}

// Local concavity from the visible hemisphere. Limit darkening across depth edges.
float contact(vec3 p, vec3 n, float distanceZ) {
    if (distanceZ > 110.0) return 1.0;
    float radius = 0.87 + 0.021 * distanceZ;
    vec2 size = vec2(textureSize(scene, 0));
    vec2 stride = min(0.08 * size.y, focalPixels * radius / distanceZ) / size;
    float obscured = 0.0;
    vec2 spoke = vec2(0.78, 0.625);
    for (int i = 0; i < 16; ++i) {
        float reach = (float(i) + 1.0) / 16.0;
        vec2 tap = clamp(uv + stride * spoke * reach, 0.5 / size, 1.0 - 0.5 / size);
        tap = (floor(tap * size) + 0.5) / size;
        vec3 diff = direction(tap) * depth(texture(surfaceDepth, tap).x) - p;
        float len = length(diff);
        float cosTheta = max(0.0, (dot(n, diff) - 0.007) / max(0.001, len) - 0.065);
        obscured += cosTheta * (1.0 - smoothstep(0.05, radius, len));
        spoke = mat2(-0.737369, 0.67549, -0.67549, -0.737369) * spoke;
    }
    return 1.0 - min(0.60, obscured * 0.155) * (1.0 - smoothstep(50.0, 110.0, distanceZ));
}

vec2 ripples(vec2 p, float footprint) {
    vec2 drift = vec2(0.67, -0.31) * seconds;
    vec2 swell = (fleck(p * 0.31 - drift * 0.34).xy - 0.5) * 0.13;
    vec2 small = (fleck(turn * p * vec2(1.8, 5.9) + drift).gb - 0.5) * 0.105;
    vec2 wind = (fleck(p * vec2(8.4, 16.2) + vec2(0.86, -2.3) * seconds).ra - 0.5) * 0.048;
    float wave = cos(dot(p, vec2(0.56, 2.4)) - 2.43 * seconds + 3.5 * swell.x);
    return (swell + vec2(0.008, 0.034) * wave) * (1.0 - smoothstep(0.58, 3.5, footprint))
        + small * (1.0 - smoothstep(0.13, 0.49, footprint))
        + wind * (1.0 - smoothstep(0.035, 0.17, footprint));
}

vec3 sea(vec3 ray, float waterZ, float groundZ) {
    vec4 water = texture(waterPigment, uv);
    vec2 slope = texture(waterSlope, uv).xy;
    vec3 surface = vec3(slope.x, sqrt(max(0.0001, 1.0 - dot(slope,slope))), slope.y);
    float t = water.a > 0.0 ? waterZ : (waterLevel - eye.y) / min(-0.00001, ray.y);
    if (t < 0.0 || t > nearFar.y) t = waterZ;
    vec3 p = eye + ray * t;
    vec3 v = -normalize(ray);
    float incidence = max(0.0, dot(-ray, surface));
    vec2 bump = ripples(p.xz, t / (focalPixels * max(0.07, incidence)));
    vec3 n = normalize(surface + vec3(bump.x, 0.0, bump.y));
    vec3 reflected = reflect(-v, n);
    vec2 bend = vec2(dot(n.xz, normalize(rays[0].xz)), dot(n.xz, normalize(rays[2].xz)));
    // Reject samples pulled over an above-water object at a refractive edge.
    float thickness = max(0.0, groundZ - waterZ);
    vec2 transmitted = clamp(uv - bend * min(0.13, 0.078 * thickness), 0.001, 0.999);
    float behind = depth(texture(surfaceDepth, transmitted).r);
    float level = depth(texture(waterDepth, transmitted).r);
    if (behind <= level) {
        behind = groundZ;
        transmitted = uv;
    }
    float path = max(0.0, behind - t) * length(ray);
    vec3 under = texture(scene, transmitted).rgb;
    float pass = sunlight(p, surface) * cloudShade(p);
    vec3 tint = pow(water.rgb, vec3(2.2));
    vec3 deep = vec3(0.006, 0.063, 0.081) + tint * 0.30;
    vec3 bank = vec3(0.014, 0.187, 0.171) + tint * 0.41;
    vec3 fluid = mix(bank, deep, smoothstep(0.0, 6.0, path));
    fluid *= 0.36 + 0.76 * pass;
    vec3 transmittance = exp(-vec3(1.07, 0.46, 0.34) * path);
    fluid = mix(fluid, under * vec3(0.90, 1.12, 1.10), transmittance);

    // Reflect the actual above-water mesh. Uncovered pixels see the same sky.
    float drift = 0.45 / (1.0 + 0.029 * t);
    vec2 sampleAt = clamp(uv + vec2(0.54, 1.0) * bend * drift, 0.001, 0.999);
    // A sea-level mirror is valid only on the horizontal ocean. The raised
    // river uses its actual slope and reflects the sky with a rougher finish.
    vec4 mirror = texture(reflection, sampleAt) * (1.0 - water.a);
    vec3 air = sky(reflected);
    vec3 reflectionLight = mirror.rgb + air * (1.0 - mirror.a);
    float facing = sat(dot(v, n));
    float fresnel = 0.062 + mix(0.88, 0.32, water.a) * pow(1.0 - facing, 4.15);
    vec3 result = mix(fluid, reflectionLight, fresnel);
    float aim = sat(dot(reflected, sun));
    vec3 sparkle = vec3(1.0, 0.70, 0.32) * (6.1 * pow(aim, 1310.0) + 0.95 * pow(aim, 105.0));
    result += pass * sparkle;
    // Contact foam follows the depth gradient against land and hulls.
    float shallows = max(0.0, groundZ - t) * incidence;
    float wash = field(turn * p.xz * 2.3 + 2.0 * bump + vec2(0.06, 0.15) * seconds);
    float line = 1.0 - smoothstep(0.012, 0.052 + 0.18 * sq(wash), shallows);
    result = mix(result, vec3(0.74, 0.84, 0.79) * (0.44 + 0.75 * pass), line * smoothstep(0.2, 0.62, wash));
    return atmosphere(result, p, -v);
}

void main() {
    vec3 ray = direction(uv);
    float solid = texture(surfaceDepth, uv).x;
    float water = texture(waterDepth, uv).x;
    vec3 result;
    if (water < solid) {
        result = sea(ray, depth(water), depth(solid));
    } else if (solid >= 1.0) {
        result = sky(normalize(ray));
    } else {
        float z = depth(solid);
        vec3 n = texture(normalMap, uv).xyz * 2.0 - 1.0;
        result = texture(scene, uv).rgb * contact(ray * z, n, z);
    }
    colour = vec4(result, 1.0);
}
