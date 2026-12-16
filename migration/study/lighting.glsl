// Shared linear-light atmosphere. Positions are metres, time is exported ticks / 30.
uniform vec3 eye, sun;
uniform float seconds, waterLevel;
uniform mat4 nearLight, farLight;
uniform vec2 texelMetres;
uniform sampler2DShadow nearShadow, farShadow;
uniform sampler2D noiseMap;

const vec3 daylight = vec3(2.45, 1.72, 1.02);
const mat2 turn = mat2(0.8, 0.6, -0.6, 0.8);
float sq(float x) { return x * x; }
float sat(float x) { return clamp(x, 0.0, 1.0); }
vec4 fleck(vec2 p) {
    vec2 f = fract(p);
    vec2 s = floor(p) + f * f * (3.0 - 2.0 * f);
#ifdef SCREEN_PASS
    // At shorelines a neighbouring pixel can execute a different branch.
    // Screen passes filter wave bands by projected size instead of derivatives.
    return textureLod(noiseMap, (s + 0.5) / 512.0, 0.0);
#else
    return textureGrad(noiseMap, (s + 0.5) / 512.0, dFdx(p) / 512.0, dFdy(p) / 512.0);
#endif
}
float field(vec2 p) {
    float a = fleck(p).x;
    p = turn * p * 2.14;
    float b = fleck(p).y;
    p = turn * p * 2.06;
    return 0.54 * a + 0.30 * b + 0.16 * fleck(p).z;
}

float filtered(sampler2DShadow tex, vec3 p) {
    vec2 delta = vec2(1.23) / vec2(textureSize(tex, 0));
    float sum = 0.0;
    for (int x = -1; x <= 1; ++x)
        for (int y = -1; y <= 1; ++y)
            sum += textureLod(tex, p + vec3(vec2(x, y) * delta, 0), 0.0);
    return sum / 9.0;
}
float sunlight(vec3 p, vec3 n) {
    // Push the receiver across the filter footprint on grazing slopes.
    float slope = 1.0 - abs(dot(n, sun));
    vec3 push = (0.27 + 1.16 * slope) * n + 0.40 * sun;
    vec3 a = (nearLight * vec4(p + texelMetres.x * push, 1)).xyz;
    vec3 b = (farLight * vec4(p + texelMetres.y * push, 1)).xyz;
    float edge = smoothstep(0.74, 0.97, max(abs(a.x), abs(a.y)));
    float outside = smoothstep(0.80, 0.97, max(abs(b.x), abs(b.y)));
    float coarse = 1.0;
    if (edge > 0.0 && outside < 1.0)
        coarse = mix(filtered(farShadow, b * 0.5 + 0.5), 1.0, outside);
    if (edge < 1.0) coarse = mix(filtered(nearShadow, a * 0.5 + 0.5), coarse, edge);
    return coarse;
}

vec2 vapour(vec3 p, vec3 ray) {
    return (p.xz + ray.xz * ((215.0 - p.y) / max(0.042, ray.y)) + vec2(1.8, 0.53) * seconds)
        * vec2(0.0092, 0.014);
}
float cloudShade(vec3 p) {
    return 1.0 - 0.23 * smoothstep(0.49, 0.76, field(vapour(p, sun)));
}
vec3 horizon(vec3 dir) {
    float alignment = max(dot(dir, sun), 0.0);
    return mix(vec3(0.42, 0.60, 0.68), vec3(1.15, 0.76, 0.43), pow(alignment, 4.0));
}
vec3 atmosphere(vec3 radiance, vec3 p, vec3 dir) {
    float dist = length(p - eye);
    float altitude = max(0.0, (p.y + eye.y) * 0.5 - waterLevel);
    float haze = 0.0023 + 0.0042 * exp(-0.055 * altitude);
    float scatter = 1.0 - exp(-haze * max(0.0, dist - 3.0));
    vec3 mist = horizon(dir) * vec3(0.78, 0.79, 0.88);
    mist += vec3(0.96, 0.54, 0.18) * pow(sat(dot(dir, sun)), 24.0);
    return mix(radiance, mist, scatter);
}
vec3 sky(vec3 ray) {
    float alignment = sat(dot(ray, sun));
    float height = sat(ray.y);
    float sunward = pow(alignment, 6.0);
    vec3 blue = mix(horizon(ray), vec3(0.059, 0.197, 0.355), 1.0 - exp(-3.65 * height));
    blue += vec3(0.89, 0.49, 0.18) * pow(alignment, 17.0);

    // A high, thin layer and a lower body are advected at different speeds.
    vec2 q = vapour(eye, ray);
    float high = field(q * vec2(0.65, 2.9) + seconds * vec2(0.010, 0.021));
    blue += vec3(0.245, 0.22, 0.175) * smoothstep(0.52, 0.77, high) * smoothstep(0.05, 0.32, height);
    vec2 bend = fleck(q * 0.49).gb - 0.5;
    vec2 uvw = q + bend + 0.28 * (fleck(q * 2.7).rg - 0.5);
    float column = field(uvw) + 0.10 * (field(uvw * 4.0) - 0.5);
    float opacity = smoothstep(0.49, 0.625, column) * smoothstep(0.022, 0.15, height);
    float side = field(uvw + sun.xz * 0.30);
    float lit = sat(0.66 + 2.2 * (column - side) - (column - 0.52));
    vec3 vapourLight = mix(vec3(0.34, 0.40, 0.49), vec3(1.22, 1.05, 0.80), lit);
    vapourLight += vec3(1.06, 0.65, 0.32) * sunward * (1.0 - smoothstep(0.48, 0.69, column));
    blue = mix(blue, vapourLight, opacity * 0.88);
    float disc = smoothstep(0.99982, 0.99994, alignment);
    blue += vec3(1.0, 0.74, 0.40) * (17.0 * disc + 2.55 * pow(alignment, 350.0)) * (1.0 - 0.78 * opacity);
    return blue;
}
