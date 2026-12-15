#import bevy_pbr::{
    forward_io::VertexOutput,
    mesh_view_bindings::{view, fog, lights},
}
#ifdef TONEMAP_IN_SHADER
#import bevy_core_pipeline::tonemapping::tone_mapping
#endif

struct SkyLight {
    front: vec4<f32>,
    air: vec4<f32>,
}
@group(#{MATERIAL_BIND_GROUP}) @binding(0) var<uniform> sky: SkyLight;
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
    // Fog can change when a traveller steps under a lintel. The daylight
    // watch, cloud cover and stars stay on the island's clock.
    let weather = sky.front;
    let mist = fog.base_color.rgb;
    let amber = sky.air.x;
    let night = sky.air.y;
    let day = 1. - night;
    let overcast = 0.46 * sky.air.z + 0.54 * sky.air.w;
    let sun = lights.directional_lights[0].direction_to_light;
    let sunward = max(dot(ray, sun), 0.);
    // The longest path through sea air ends at the colour of the far
    // headlands. The short path overhead keeps its deep blue, even at dusk.
    let noon = mix(vec3(0.042, 0.261, 0.589), vec3(0.207, 0.141, 0.328), amber);
    let clear = mix(vec3(0.010, 0.016, 0.066), noon, day);
    let upper = mix(clear, mist * 0.72, overcast * 0.78);
    let elevation = max(ray.y, 0.);
    let lift = elevation / (0.26 + 0.74 * elevation);
    var color = mix(mist, upper, lift);
    color *= 1. - 0.42 * smoothstep(0.41, 1., elevation);
    let gold = mix(vec3(1.0, 0.92, 0.74), vec3(1.36, 0.52, 0.19), amber);
    let beam = day * (1. - 0.85 * overcast);
    let scatter = sunward * sunward * sunward * sunward;
    color += beam * gold * (0.23 * scatter + 0.64 * pow(sunward, 77.)) * lift;
    color += beam * gold * 2. * smoothstep(0.99952, 0.99964, sunward);
    if night > 0. {
        let moon = normalize(vec3(0.33, 0.492, -1.));
        let disk = 1. - smoothstep(0.042, 0.045, distance(ray, moon));
        let shade = smoothstep(0.039, 0.042, distance(ray, normalize(moon + vec3(-0.021, 0.009, 0.))));
        let halo = 0.077 * pow(max(dot(ray, moon), 0.), 90.);
        let flecks = stars(ray) * 0.61 * smoothstep(0.19, 0.49, ray.y);
        color += night * (1. - overcast) * vec3(0.64, 0.81, 1.)
            * (flecks * (1. - disk) + disk * shade + halo);
    }

    // Intersect the sky and the sun shaft with the same travelling cloud deck.
    let altitude = max(0.08, ray.y);
    let travel = max(1., weather.z - view.world_position.y) / altitude;
    let uv = (view.world_position.xz + ray.xz * travel) / 720. + weather.xy;
    let field = textureSample(clouds, sky_filter, uv).rg;
    let veil = textureSample(clouds, sky_filter, uv * vec2(0.68,1.44) - weather.xy * 0.38).rg;
    // Fade remote, edge-on cloud into the lower atmosphere. The thick
    // underside keeps the blue of the sky, with warm silver on thin edges
    // facing the sun. Green is the baked sunward optical depth response.
    let visible = smoothstep(0.085, 0.34 + 0.10 * overcast, elevation);
    let density = field.r + weather.w;
    let coverage = smoothstep(0.40, 0.60, density);
    let core = smoothstep(0.49, 0.84, density);
    let glow = smoothstep(0.27, 0.94, field.g) * (1. - 0.62 * core);
    let silver = (1. - smoothstep(0.46, 0.62, density)) * (0.24 + 0.58 * scatter);
    let slate = mix(mist * 0.61, vec3(0.20, 0.29, 0.42), day * (1. - 0.5 * amber));
    let lit = mix(mist * 1.32, gold * vec3(1.19, 1.27, 1.47), day);
    let bank = mix(slate, lit, min(1., glow + silver) * (1. - 0.62 * overcast));
    color = mix(color, lit, smoothstep(0.5,0.88,veil.r + weather.w) * visible * 0.10);
    color = mix(color, bank, coverage * visible);

#ifdef TONEMAP_IN_SHADER
    return tone_mapping(vec4(color, 1.), view.color_grading);
#else
    return vec4(color, 1.);
#endif
}
