uniform bool mirrored;
in vec3 world, local, facing, grainNormal, pigment;
flat in int kind;
layout(location=0) out vec4 radiance;
layout(location=1) out vec4 direction;

vec3 relief(vec3 n, float h) {
    vec3 x = dFdx(world), y = dFdy(world);
    vec3 a = cross(y, n), b = cross(n, x);
    float det = dot(x, a);
    vec3 grad = (a * dFdx(h) + b * dFdy(h)) * sign(det) / max(1e-8, abs(det));
    return normalize(n - grad * inversesqrt(1.0 + 8.0 * dot(grad, grad)));
}

void main() {
    vec3 v = normalize(eye - world);
    vec3 n = dot(facing, facing) > 0.0001 ? normalize(facing) : normalize(cross(dFdx(world), dFdy(world)));
    if (dot(v, n) < 0.0) n = -n;
    float dist = length(world - eye);
    vec3 base = pow(clamp(pigment, vec3(0.012), vec3(1)), vec3(2.2));
    vec3 a = abs(grainNormal);
    vec2 plane = a.y > max(a.x, a.z) ? local.xz : (a.x > a.z ? local.zy : local.xy);
    vec2 grain = local.xz + local.y * vec2(0.38, 0.81);
    float mottling = field(grain * 0.59) - 0.5;
    vec4 grit = fleck(plane * 9.0);
    float fine = fleck(plane * 67.1).g - 0.5;
    float wet = 1.0 - smoothstep(0.0, 0.46, world.y - waterLevel + 0.12 * mottling);
    float height = 0.0;
    float sheen = 0.055;
    float polish = 24.0;
    float transmit = 0.0;
    if (kind == 1) {
        // Vessel detail follows local coordinates while the boat crosses.
        float warp = 0.004 * sin(plane.y * 5.9) + 0.011 * mottling;
        vec2 st = vec2(plane.x + warp, plane.y);
        float vein = field(st * vec2(69, 2.65)) - 0.5;
        float cut = fleck(st * vec2(225, 4.76)).a - 0.5;
        base *= 1.0 + 0.54 * vein + 0.26 * cut + 0.19 * mottling;
        height = 0.0017 * vein + 0.00047 * cut;
        sheen = 0.095;
        polish = 54.0;
    } else if (kind == 2) {
        base *= 0.91 + 0.14 * grit.r + 0.19 * mottling;
        height = 0.00055 * fine;
        sheen = 0.86;
        polish = 126.0;
    } else if (kind == 3) {
        float weave = sin(plane.x * 594.0) * sin(plane.y * 418.0);
        weave *= 1.0 - smoothstep(0.0008, 0.006, length(fwidth(plane)));
        base *= 1.0 + 0.085 * weave + 0.31 * mottling + 0.17 * fine;
        height = 0.00022 * weave + 0.002 * grit.z;
        transmit = 0.26;
    } else if (kind == 4) {
        base *= 1.0 + 0.46 * mottling + 0.13 * fine;
        transmit = 0.57;
        sheen = 0.14;
        polish = 42.0;
    } else if (kind == 5) {
        base += vec3(1.06, 0.34, 0.054);
        sheen = 0.95;
        polish = 108.0;
    } else {
        // Small chips catch directional light, larger tonal shifts survive distance.
        float sediment = fleck(grain * 3.7).b - 0.5;
        float pore = smoothstep(0.78, 0.99, fleck(plane * 46.5).r);
        base *= 1.0 + 0.40 * mottling + 0.27 * sediment + 0.19 * fine - 0.16 * pore;
        base *= mix(vec3(1.0), vec3(0.50, 0.65, 0.68), wet);
        height = 0.010 * sediment + 0.0056 * (grit.g - 0.5) + 0.0012 * fine - 0.0008 * pore;
    }
    float shadow = sunlight(world, n);
    n = relief(n, height * (1.0 - smoothstep(19.0, 68.0, dist)));
    float nl = dot(n, sun);
    float nv = sat(dot(n, v));
    float incidence = max(0.0, nl);
    float visibility = shadow * cloudShade(world);
    float sunward = sat(dot(sun, -v));
    vec3 skyFill = mix(vec3(0.24, 0.158, 0.113), vec3(0.29, 0.43, 0.58), sat(0.57 * n.y + 0.57));
    vec3 shade = base * (skyFill + vec3(0.054, 0.041, 0.022));
    vec3 diffuse = base * daylight * incidence;
    diffuse += base * vec3(2.55, 1.93, 0.73) * transmit * (0.12 + max(0.0, -nl)) * (0.64 + 1.15 * sunward);
    float edge = pow(1.0 - nv, 3.5);
    vec3 spec = vec3(1.0);
    if (kind == 2) {
        spec = mix(vec3(0.7), base * 2.0, 0.65);
        shade += horizon(reflect(-v, n)) * spec * (0.095 + 0.29 * edge) * sat(0.48 + 0.5 * n.y);
    }
    float gloss = pow(sat(dot(n, normalize(sun + v))), polish);
    vec3 shine = daylight * spec * (sheen + 0.12 * wet) * gloss * smoothstep(-0.05, 0.15, nl);
    vec3 rim = vec3(1.0, 0.61, 0.23) * edge * (0.058 + 0.27 * pow(sunward, 3.0)) * (0.5 + incidence);
    vec3 lit = shade + visibility * (diffuse + shine + rim);
    if (kind == 5) lit += vec3(2.82, 1.12, 0.17);
    if (mirrored && world.y < waterLevel - 0.025) discard;
    radiance = vec4(atmosphere(lit, world, -v), 1.0);
    direction = vec4(n * 0.5 + 0.5, 1.0);
}
