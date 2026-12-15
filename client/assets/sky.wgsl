#import bevy_pbr::{
    forward_io::VertexOutput,
    mesh_view_bindings::{view, fog, lights},
}
#ifdef TONEMAP_IN_SHADER
#import bevy_core_pipeline::tonemapping::tone_mapping
#endif

@group(#{MATERIAL_BIND_GROUP}) @binding(0) var<uniform> weather: vec4<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(1) var clouds: texture_2d<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(2) var sky_filter: sampler;

fn speck(p: vec2<f32>) -> f32 {
    var q = fract(p.xyx * vec3(0.1071, 0.1037, 0.0931));
    q += dot(q, q.yzx + 23.73);
    return fract((q.x + q.y) * q.z);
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
    let noon = mix(vec3(0.059, 0.32, 0.63), vec3(0.414, 0.205, 0.36), amber);
    let upper = mix(vec3(0.012, 0.019, 0.066), noon, day);
    let horizon = mist * (1.10 + 0.40 * day);
    var color = mix(horizon, upper, smoothstep(0., 0.53, ray.y));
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

    // Intersect the sky and the sun shaft with the same travelling cloud deck.
    let altitude = max(0.032, ray.y);
    let travel = max(1., weather.z - view.world_position.y) / altitude;
    let uv = (view.world_position.xz + ray.xz * travel) * weather.w + weather.xy;
    let field = textureSample(clouds, sky_filter, uv).rg;
    let veil = textureSample(clouds, sky_filter, uv * vec2(0.68,1.44) - weather.xy * 0.38).rg;
    let visible = smoothstep(0.055, 0.23, ray.y);
    let coverage = smoothstep(0.435,0.575,field.r) * visible;
    let glow = smoothstep(0.23, 0.96, field.g) * (1. - 0.46 * smoothstep(0.52, 0.89, field.r));
    let edge = 1. - smoothstep(0.47, 0.60, field.r);
    let slate = mix(mist * 0.64, vec3(0.23, 0.37, 0.55), day * (1. - amber));
    let sunlit = mix(mist * 1.62, gold * vec3(1.47, 1.53, 1.78), day);
    let bank = mix(slate, sunlit, glow + 0.22 * edge + 0.65 * pow(sunward, 6.) * edge);
    color = mix(color, sunlit, smoothstep(0.4,0.84,veil.r) * visible * 0.24);
    color = mix(color, bank, coverage * 0.94);

#ifdef TONEMAP_IN_SHADER
    return tone_mapping(vec4(color, 1.), view.color_grading);
#else
    return vec4(color, 1.);
#endif
}
