#import bevy_pbr::{
    forward_io::{VertexOutput, FragmentOutput},
    mesh_view_bindings::{view, lights, clusterable_objects},
    pbr_types, mesh_view_types, shadows, clustered_forward as clustering,
    pbr_fragment::pbr_input_from_standard_material,
    pbr_functions::main_pass_post_lighting_processing,
}
#ifdef VERTEX_UVS_A
#import "pigments.wgsl"::{pigment_surface,glaze}
#endif

@group(#{MATERIAL_BIND_GROUP}) @binding(100) var<uniform> world_seconds: f32;
@group(#{MATERIAL_BIND_GROUP}) @binding(103) var clouds: texture_2d<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(104) var sky_filter: sampler;
@group(#{MATERIAL_BIND_GROUP}) @binding(105) var<uniform> weather: vec4<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(108) var hillside: texture_2d<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(109) var hillside_filter: sampler;
@group(#{MATERIAL_BIND_GROUP}) @binding(110) var<uniform> survey: vec4<f32>;
#ifdef MAY_DISCARD
#import "leaf.wgsl"::leaf_at
#endif


// Local sky occlusion from the actual planted joints. A material sees
// at most the pairs touching this four-metre tile. The solid angle of
// a raised foot falls with its distance to the receiver, even on stairs.
struct Contacts {
    grid: vec4<f32>,
    tiles: array<vec4<u32>, 16>,
    feet: array<vec4<f32>, 40>,
}
@group(#{MATERIAL_BIND_GROUP}) @binding(112) var<uniform> contacts: Contacts;

fn foot_shade(foot: vec4<f32>, q: vec3<f32>, n: vec3<f32>) -> f32 {
    let to_foot = foot.xyz - q;
    let d2 = max(dot(to_foot, to_foot), 0.0001);
    let horizon = max(dot(to_foot, n), 0.) * inverseSqrt(d2);
    // Subtract the contribution at five radii so each tile edge is seamless.
    let cover = max(foot.w / (foot.w + d2) - 1. / 26., 0.);
    return horizon * cover;
}

fn contact_sky(q: vec3<f32>, n: vec3<f32>) -> f32 {
    if contacts.grid.w == 0. || n.y <= 0. { return 1.; }
    let tile = (q.xz - contacts.grid.xy) * contacts.grid.z;
    if any(tile < vec2(0.)) || any(tile >= vec2(8.)) { return 1.; }
    let address = u32(tile.x) + u32(tile.y)*8u;
    var pairs = contacts.tiles[address/4u][address%4u];
    var cover = 0.;
    while pairs != 0u {
        let i = 2u * countTrailingZeros(pairs);
        cover += foot_shade(contacts.feet[i], q, n);
        cover += foot_shade(contacts.feet[i+1u], q, n);
        pairs = pairs & (pairs - 1u);
    }
    return 1. - min(cover * 0.87, 0.84);
}

// The district's matte, pigmented surfaces all share one sun. Let the sky
// fill the shadows, retaining Bevy's cascades and spatially binned lamps.
fn illuminate(s: pbr_types::PbrInput, burnished: bool, transmission: vec3<f32>) -> vec4<f32> {
    let n = s.N;
    let light = lights.directional_lights[0];
    let view_z = (view.view_from_world * s.world_position).z;
    let facing = max(0.,dot(n, light.direction_to_light));
    var shade = 1.;
    if facing > 0. && (light.flags & mesh_view_types::DIRECTIONAL_LIGHT_FLAGS_SHADOWS_ENABLED_BIT) != 0u {
        shade = shadows::fetch_directional_shadow(0u, s.world_position, s.world_normal, view_z);
    }
    var enclosure = 0.;
    let world = s.world_position.xyz;
    let district = world.xz * vec2(1.,-1.) - survey.xy;
    let extent = vec2<f32>(textureDimensions(hillside));
    if all(district >= vec2(0.)) && all(district < extent) {
        // Start the horizon ray just outside the facing wall. Its own cap
        // would otherwise occlude the sunward face. The shadow height is
        // valid for every point on a vertical, including a moving visitor.
        let uv = (district + vec2(0.5) + s.world_normal.xz * vec2(0.96,-0.96)) / extent;
        let horizon = textureSampleLevel(hillside, hillside_filter, uv, 0.).rg;
        let blocked = smoothstep(0.21,1.43,horizon.r * survey.z - world.y);
        let beyond = smoothstep(20.,34.,-view_z);
        let edge = min(district, extent-district);
        let aperture = smoothstep(-0.1,1.,world.y)*smoothstep(0.,12.,min(edge.x,edge.y));
        shade = min(shade, 1. - 0.96 * blocked * beyond * aperture);
        enclosure = horizon.g*aperture;
    }
    // A cloud intercepts the sun, not the lamplight in a doorway or
    // the cool sky already lighting the shaded side of the wall.
    let sunlight = light.color.rgb * transmission * (shade * facing);
    var light_flux = sunlight;
    let cluster = clustering::fragment_cluster_index(s.frag_coord.xy,view_z,s.is_orthographic);
    let span = clustering::unpack_clusterable_object_index_ranges(cluster);
    for(var i = span.first_point_light_index_offset; i<span.first_spot_light_index_offset; i++) {
        let lamp = clusterable_objects.data[clustering::get_clusterable_object_id(i)];
        let to_lamp = lamp.position_radius.xyz - s.world_position.xyz;
        let d2 = max(0.12, dot(to_lamp,to_lamp));
        let cutoff = d2 * lamp.color_inverse_square_range.w;
        let falloff = max(0., 1. - cutoff * cutoff);
        let lobe = max(0.,dot(n,to_lamp) * inverseSqrt(d2));
        light_flux += lamp.color_inverse_square_range.rgb * (lobe * falloff * falloff / d2);
    }
    // A cut loses blue skylight. Its sunlit rim and the opposite bank
    // still return warm diffuse light. Keep the return weakest in a
    // closed shaft and on upward faces that already see open sky.
    let sky = lights.ambient_color.rgb * (0.49 + 0.10 * n.y)
        * (vec3(1.) - enclosure * vec3(0.61,0.48,0.33));
    let open_sky = 1. - enclosure;
    let indirect = (0.004 + 0.050 * enclosure) * open_sky
        * (0.92 - 0.38*n.y) * (1. - shade * facing);
    let return_light = light.color.rgb * vec3(1., 0.89, 0.68) * indirect;
    let ambient = (sky + return_light) * contact_sky(world, s.world_normal);
    var reflected = s.material.base_color.rgb * (ambient + light_flux * 0.31831);
    if burnished {
        // A broad reflection of the overhead sky on metal polished by
        // contact. It turns with the casting and fades with daylight.
        let ray = reflect(-s.V, n);
        let sky_view = smoothstep(-0.32,0.56,ray.y) * (1. - 0.5 * enclosure);
        let edge = 1. - clamp(dot(n,s.V),0.,1.);
        let tint = s.material.base_color.rgb;
        let fresnel = mix(tint, vec3(1.), 0.26*edge*edge);
        reflected += lights.ambient_color.rgb * fresnel * (0.23 + 0.68 * sky_view);
    }
    let bisector = normalize(light.direction_to_light + s.V);
    let glint = max(dot(n, bisector), 0.);
    let lobe = glint*glint*glint*glint;
    let polish = 1. - s.material.perceptual_roughness;
    let glow = sunlight * (0.002 + lobe * (0.002 + 0.05*polish*polish*lobe));
    return vec4((reflected + glow) * view.exposure, 1.);
}

#ifdef VERTEX_UVS_A
// Two sizes of disturbance travel together. Filter across the long
// footprint of a grazing ray, where individual ripples stop resolving.
fn riffles(q: vec2<f32>, level: f32) -> vec4<f32> {
    let wave = textureSampleLevel(clouds, sky_filter, q * 0.128, level).rg;
    let chop = textureSampleLevel(clouds, sky_filter,
        vec2(q.x + q.y, q.y - q.x) * 0.427 + wave * 0.08, level + 2.25).rg;
    return vec4(wave, chop);
}
#endif

@fragment
fn fragment(v: VertexOutput, @builtin(front_facing) front: bool) -> FragmentOutput {
    // Leaf and blade normals describe the lit volume around a shoot. A
    // reversed triangle should not redirect diffuse light away from the sky.
    var opaque = v;
    opaque.color.a = 1.;
    let leaf = v.color.a < 0.99999;
    var surface = pbr_input_from_standard_material(opaque, front || leaf);
    let world = v.world_position.xyz;
    var burnished = false;
#ifdef VERTEX_UVS_A
    // UV0 is constant in material family across each surveyed face. Keep
    // derivatives uniform and the wind / skinning variants texture-free.
    let family = u32(floor(v.uv.x));
    let canvas = select(0u,family,family==5u || family==7u);
    let paint = pigment_surface(canvas, world, normalize(v.world_normal),
        surface.material.base_color.rgb, vec3(1.), 2. * fract(v.uv.x), v.uv.y, 0.);
    let finish = glaze(select(family,0u,family==12u),world,surface.N,paint,2.*fract(v.uv.x),v.uv.y,
        distance(view.world_position.xyz,world), select(0., (v.color.a-1.) / 0.75, family == 14u));
    surface.material.base_color = vec4(finish.dye,1.);
    surface.N = finish.normal;
    surface.material.perceptual_roughness = finish.roughness;
#endif
#ifdef MAY_DISCARD
    // Compile out discard entirely for opaque ground, walls and actors.
    // This lets the GPU finish their depth tests before shading the trees.
    if v.color.a < 0. {
        let imprint = leaf_at(world, v.world_normal, surface.V, v.color.a, v.position.w);
#ifndef CUTOUT_DEPTH
        if imprint.coverage < 0. { discard; }
#endif
        let marks = imprint.marks;
        let rim = imprint.rim;
        let sun = lights.directional_lights[0].direction_to_light;
        let back = max(0., -dot(surface.V, sun)) * rim;
        let fold = marks.g + 0.23 * back * marks.r;
        let pigment_leaf = vec3(0.19, 0.29, 0.55) + fold * vec3(1.63, 1.45, 0.91);
        surface.material.base_color = vec4(surface.material.base_color.rgb * pigment_leaf, 1.);
    }
#endif
    let q = vec2(world.x + world.z * 0.65, world.y + world.z * 0.74);
    // The same baked, tileable density field gives broad pigment blooms
    // and broken dry-brush strokes. Filter fine detail over the pixel.
    let brush = textureSample(clouds, sky_filter, q * vec2(0.19,0.285)).rg;
    let base = brush.r + 0.06;
    let streak = textureSample(clouds, sky_filter, (q + 0.012 * base) * vec2(0.69,3.3)).rg;
    let grain = streak.r + 0.06;
    let stroke = streak.g - 0.22;
    let sun = lights.directional_lights[0].direction_to_light;
    let upwind = world.xz + sun.xz * (max(0., weather.z - world.y) / max(0.1, sun.y));
    let vapor = textureSampleLevel(clouds, sky_filter, upwind / 720. + weather.xy, 2.).r + weather.w;
    let cloud = 1. - smoothstep(0.40, 0.68, vapor);
    let stain = 0.82 + 0.20 * base + 0.14 * floor(grain * 4.) * 0.33 + 0.095 * (stroke - 0.5);
    let fleck = smoothstep(0.79, 0.89, 0.5 * base + 0.35 * grain + 0.15 * stroke);
    let transmission = mix(vec3(0.46, 0.59, 0.74), vec3(1.07, 1.03, 0.96), cloud);
    let albedo = surface.material.base_color.rgb * stain + fleck * vec3(0.09,0.063,0.04);
    surface.material.base_color = vec4(albedo, 1.);
#ifdef VERTEX_UVS_A
    burnished = family == 13u;
    if burnished { surface.material.perceptual_roughness = 0.31; }
    if (family == 12u) {
        // The clipped bed supplies depth in metres, sky shelter and the
        // wake from the turning floats. UV0 carries world velocity in m/s.
        let depth = v.color.r;
        let shelter = v.color.g;
        let wake = v.color.b;
        let current = vec2((v.uv.x - 12.5)*8.,v.uv.y);
        let speed = length(current);
        let strength = smoothstep(0.02, 0.21, speed);
        let gust = vec2(0.82,0.40) * (0.036 * (1. - shelter));
        let drift = (current + gust) * 3.2;
        let pixels = 0.5 * view.viewport.w * view.clip_from_view[1][1] * v.position.w;
        let footprint = 1. / max(0.05, pixels * max(0.12, abs(surface.V.y)));
        let level = log2(66. * footprint);
        // Restart each advected parcel only while its contribution is zero.
        let t0 = fract(world_seconds / 3.2);
        let t1 = fract(t0 + 0.5);
        let a = riffles(world.xz - drift * (t0 - 0.5), level);
        let b = riffles(world.xz - drift * (t1 - 0.5), level);
        let field = mix(b, a, smoothstep(0., 0.5, min(t0, 1.-t0)));
        let large = field.xy - vec2(0.445, 0.719);
        let small = field.zw - vec2(0.445, 0.719);
        let slope = (large + 0.72 * small.yx) * (0.18 + 0.24*strength + 0.36*wake);
        let n = normalize(vec3(slope.x,1.,slope.y));
        let ray = reflect(-surface.V,n);
        let rim = 1. - clamp(dot(surface.V,n),0.,1.);
        let shallow = 1. - smoothstep(0.01,0.67,depth);
        let resolved = 1. - smoothstep(0.08,0.46,footprint);
        // Ochre gravel shows through the ankle-deep margins. Narrow glints
        // follow the moving surface while sky reflected under a bridge fades.
        let bed = mix(vec3(0.005,0.068,0.079), vec3(0.136,0.182,0.084), shallow);
        let sky = mix(vec3(0.041,0.17,0.31),vec3(0.31,0.51,0.59),
            1. - smoothstep(0.,0.57,ray.y));
        let mirror = (0.12 + 0.77*rim*rim*rim) * (1. - shelter);
        let sparkle = smoothstep(0.969,0.999,dot(ray,sun))*cloud;
        let crest = smoothstep(0.12,0.29,large.y - small.x + 0.38 * small.y);
        let line = 1. - smoothstep(0.014,0.081,abs(large.x + small.y*0.51));
        let ripple = resolved * (0.04 + 0.13*strength) * crest;
        let bubbles = clamp(wake * (0.22 + 0.9*crest + 0.67*line)
            + shallow * strength * (0.06 + 0.36*crest) * line,0.,1.);
        let pool = bed * (0.80 + 0.30*field.z + 0.46*shallow*line*resolved);
        let surface_light = mix(pool,sky,mirror) + ripple * vec3(0.51,0.83,0.87);
        let water = mix(surface_light, vec3(0.57,0.81,0.77), bubbles * resolved);
        surface.N = n;
        surface.material.base_color = vec4((water + sparkle * vec3(1.4,1.1,0.72))
            * (1. - 0.47*shelter),1.);
        surface.material.perceptual_roughness = 0.31;
    }
#endif
    if (v.color.a > 1.9) {
        // Project the pixel onto the mean water plane. At a grazing angle
        // the footprint grows rapidly, filtering out unresolved highlights.
        let pixels = 0.5 * view.viewport.w * view.clip_from_view[1][1] * v.position.w;
        let footprint = 1. / max(0.05, pixels * max(0.10, abs(surface.V.y)));
        let level = log2(78. * footprint);
        // Long streaks follow the incoming swell. Finer chop crosses it
        // with the moving weather front. Both continue onto the sparse sea.
        let swell_uv = vec2(dot(world.xz, vec2(0.954,-0.298)),
            dot(world.xz, vec2(0.298,0.954)) + 1.86 * world_seconds);
        let swell = textureSampleLevel(clouds, sky_filter, swell_uv * vec2(0.0033,0.012),level-3.7).rg;
        let ripple = textureSampleLevel(clouds, sky_filter,
            swell_uv * vec2(0.046,0.153) + 0.105 * swell,level).rg;
        let wind = world.xz - vec2(0.82,0.40) * world_seconds;
        let chop = textureSampleLevel(clouds, sky_filter,
            vec2(0.31 * wind.x + 0.15 * wind.y, 0.22 * wind.y - 0.11 * wind.x)
            + 0.053 * ripple,level+1.2).rg;
        let shoal = clamp(v.color.r,0.,1.);
        let slope = vec2(ripple.g - 0.72 + chop.r - 0.44, ripple.r - 0.44 + chop.g - 0.72);
        let n = normalize(surface.N + vec3(0.21*slope.x,0.,0.29*slope.y) * (1.-0.46*shoal));
        surface.N = n;
        let depth_tone = smoothstep(0.06,0.96,shoal);
        let sea = mix(vec3(0.004,0.042,0.094),vec3(0.027,0.238,0.214),depth_tone);
        let body = sea * (0.64 + 0.51*swell.r + 0.31*ripple.r);

        // The reflected ray meets the same cloud deck as the sky. A broad
        // cool rim gives way to small warm flashes towards the sun.
        let ray = reflect(-surface.V,n);
        let sky_uv = (world.xz + ray.xz * (weather.z-world.y)/max(0.10,ray.y)) / 720. + weather.xy;
        let bank = textureSampleLevel(clouds, sky_filter, sky_uv, max(3.,level+0.4)).r + weather.w;
        let haze = (1.-smoothstep(0.,0.56,ray.y)) + smoothstep(0.40,0.60,bank)*0.55;
        let reflected = vec3(0.031,0.098,0.194) + haze * vec3(0.108,0.132,0.135);
        let rim = 1.-clamp(dot(surface.V,n),0.,1.);
        let mirror = 0.057 + 0.68*rim*rim*rim;
        let spark = smoothstep(0.962,0.999,dot(ray,sun)) * cloud;
        let shine = vec3(1.04,0.87,0.56) * spark*spark * (0.18+0.82*chop.g);

        // In the last metre of depth, broken crests bend around the
        // surveyed shelf. Their phase advances towards shallower water.
        let phase = 26.*sqrt(1.-shoal) + 2.31*world_seconds + 3.*swell.r + 1.4*ripple.r;
        let resolved = 1.-smoothstep(0.48,1.9,footprint);
        let lip = 0.23*sin(phase)*resolved + 0.44*ripple.r + 0.56*chop.r;
        let wash_line = smoothstep(0.96,0.998,shoal) * (0.22+0.41*ripple.g);
        let crest = smoothstep(0.69,0.97,shoal) * smoothstep(0.51,0.80,lip);
        let foam = max(wash_line,crest) * (0.54+0.46*chop.g);
        let water = mix(body,reflected,mirror) + shine;
        surface.material.base_color = vec4(mix(water,vec3(0.49,0.72,0.66),foam),1.);
        surface.material.perceptual_roughness = 0.43;
    }
    var output: FragmentOutput;
    output.color = main_pass_post_lighting_processing(surface, illuminate(surface,burnished,transmission));
    return output;
}
