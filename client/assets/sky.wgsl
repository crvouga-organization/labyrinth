#import bevy_pbr::{
    forward_io::VertexOutput,
    mesh_view_bindings::{view, globals, fog, lights},
}
#ifdef TONEMAP_IN_SHADER
#import bevy_core_pipeline::tonemapping::tone_mapping
#endif

@group(#{MATERIAL_BIND_GROUP}) @binding(0) var<uniform> banks: array<vec4<f32>, 8>;

fn speck(p: vec2<f32>) -> f32 {
    var q = fract(p.xyx * vec3(0.1071, 0.1037, 0.0931));
    q += dot(q, q.yzx + 23.73);
    return fract((q.x + q.y) * q.z);
}

fn brush(p: vec2<f32>) -> f32 {
    let cell = floor(p);
    let t = smoothstep(vec2(0.), vec2(1.), fract(p));
    let a = mix(speck(cell), speck(cell + vec2(1., 0.)), t.x);
    let b = mix(speck(cell + vec2(0., 1.)), speck(cell + vec2(1.)), t.x);
    return mix(a, b, t.y) - 0.5;
}

// Three scales of rising lobes, cut off with a long horizontal brush.
fn billow(p: vec2<f32>, rise: f32) -> f32 {
    let x = p.x - vec4(-0.52, -0.145, 0.236, 0.575);
    let y = p.y - vec4(0.207, 0.49, rise, 0.161);
    let d = vec4(0.253, 0.421, 0.322, 0.187) - sqrt(x*x + y*y);
    let top = max(max(d.x, d.y), max(d.z, d.w));
    let skirt = 0.158 - length((p - vec2(0.012, 0.115)) * vec2(0.175, 1.));
    let tail = 0.022 - length((p - vec2(0.52, -0.054)) * vec2(0.05, 1.));
    return max(tail, min(p.y, max(top, skirt)));
}

// Stereographic coordinates keep the stars continuous at the zenith.
fn stars(ray: vec3<f32>) -> f32 {
    let uv = 41. * ray.xz / (1. + max(ray.y, 0.));
    let cell = floor(uv);
    let light = speck(cell);
    let center = 0.22 + 0.56 * vec2(speck(cell + 14.), speck(cell - 15.));
    let dist = length(fract(uv) - center) * (1. + max(ray.y, 0.));
    return smoothstep(0.86, 1., light) * (1. - smoothstep(0.01, 0.14, dist));
}

@fragment
fn fragment(v: VertexOutput) -> @location(0) vec4<f32> {
    let ray = normalize(v.world_position.xyz - view.world_position);
    // Follow the scene's changing mist and sun. No second dusk timetable.
    let mist = fog.base_color.rgb;
    let day = smoothstep(0.058, 0.365, mist.g);
    let amber = smoothstep(0., 0.36, mist.r - mist.g);
    let sun = lights.directional_lights[0].direction_to_light;
    let sunward = max(dot(ray, sun), 0.);
    let noon = mix(vec3(0.09, 0.488, 0.83), vec3(0.414, 0.205, 0.36), amber);
    let upper = mix(vec3(0.012, 0.019, 0.066), noon, day);
    let horizon = mist * (1.10 + 0.40 * day);
    var color = mix(horizon, upper, smoothstep(0., 0.51, ray.y));
    color *= 1. - 0.51 * smoothstep(0.43, 1., ray.y);
    let gold = mix(vec3(1.0, 0.91, 0.69), vec3(1.4, 0.50, 0.16), amber);
    color += day * gold * (0.24 * pow(sunward, 4.) + 0.7 * pow(sunward, 77.));
    color += day * gold * 2. * smoothstep(0.99941, 0.99953, sunward);
    if day < 1. {
        let moon = normalize(vec3(0.33, 0.492, -1.));
        let disk = 1. - smoothstep(0.042, 0.045, distance(ray, moon));
        let shade = smoothstep(0.039, 0.042, distance(ray, normalize(moon + vec3(-0.021, 0.009, 0.))));
        let halo = 0.077 * pow(max(dot(ray, moon), 0.), 90.);
        let flecks = stars(ray) * 0.61 * smoothstep(0.19, 0.49, ray.y);
        color += (1. - day) * vec3(0.64, 0.81, 1.) * (flecks * (1. - disk) + disk * shade + halo);
    }

    // Wind shifts the panorama very slowly. Both drifts close at the hourly
    // wrap of Bevy's global clock, and the banks advance at different speeds.
    if ray.y > 0.1 && ray.y < 0.76 {
        let angle = atan2(ray.x, -ray.z) * 0.15915494;
        let drift = globals.time / 3600.;
        let far = fract(angle + 0.27 - drift) * 12.;
        let q = vec2((fract(far) - 0.5) * 2.25, (ray.y - 0.183) * 6.8);
        let bank = billow(q, 0.38) + 0.086 * brush(q * 9. + floor(far));
        let far_color = mix(mist * 1.25, vec3(1.22, 1.113, 0.93) * gold, day);
        color = mix(color, far_color, smoothstep(-0.019, 0.009, bank) * 0.59);

        let near = fract(angle + 0.043 - 2. * drift) * 8.;
        let profile = banks[u32(near) % 8u];
        let uv = vec2(fract(near) - 0.5 - profile.x, ray.y - profile.y) / profile.zw;
        let tooth = brush(uv * vec2(22., 52.));
        let curl = brush(uv * 7. + floor(near));
        let p = uv + vec2(0.074 * curl, 0.061 * curl + 0.032 * tooth);
        let edge = billow(p, 0.26 + profile.w * 0.8);
        let light = smoothstep(0.04, 0.63, p.y + curl * 0.46 - edge * 0.42);
        let rim = smoothstep(0.28, 0.66, p.y) * (1. - smoothstep(0., 0.076, edge));
        let shadow = mix(mist * 0.86, vec3(0.58, 0.795, 0.93), day * (1. - amber));
        let cream = mix(mist * 1.55, vec3(1.37, 1.34, 1.27) * gold, day);
        let paint = mix(shadow, cream, 0.12 + 0.81 * light + 0.32 * rim);
        color = mix(color, paint * (1. + tooth * 0.089), smoothstep(-0.011, 0.008, edge));
    }

#ifdef TONEMAP_IN_SHADER
    return tone_mapping(vec4(color, 1.), view.color_grading);
#else
    return vec4(color, 1.);
#endif
}
