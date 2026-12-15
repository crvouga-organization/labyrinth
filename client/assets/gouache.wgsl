#import bevy_pbr::{
    forward_io::{VertexOutput, FragmentOutput},
    mesh_view_bindings::{view, lights, clusterable_objects},
    pbr_types, mesh_view_types, shadows, clustered_forward as clustering,
    pbr_fragment::pbr_input_from_standard_material,
    pbr_functions::main_pass_post_lighting_processing,
}

@group(#{MATERIAL_BIND_GROUP}) @binding(100) var<uniform> world_seconds: f32;
@group(#{MATERIAL_BIND_GROUP}) @binding(103) var clouds: texture_2d<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(104) var sky_filter: sampler;
@group(#{MATERIAL_BIND_GROUP}) @binding(105) var<uniform> weather: vec4<f32>;
#ifdef MAY_DISCARD
@group(#{MATERIAL_BIND_GROUP}) @binding(101) var leafage: texture_2d<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(102) var leaf_filter: sampler;
#endif

fn pigment(p: vec2<f32>) -> f32 {
    var f = fract(vec3(p.xyx) * vec3(0.11369, 0.13787, 0.09987));
    f += dot(f, f.yzx + vec3(19.19));
    return fract((f.x + f.y) * f.z);
}

fn wash(p: vec2<f32>) -> f32 {
    let cell = floor(p);
    let t = smoothstep(vec2(0.), vec2(1.), fract(p));
    let bottom = mix(pigment(cell), pigment(cell + vec2(1.,0.)), t.x);
    let top = mix(pigment(cell + vec2(0.,1.)), pigment(cell + vec2(1.,1.)), t.x);
    return mix(bottom, top, t.y);
}

// The district's matte, pigmented surfaces all share one sun. Let the sky
// fill the shadows, retaining Bevy's cascades and spatially binned lamps.
fn illuminate(s: pbr_types::PbrInput) -> vec4<f32> {
    let n = s.N;
    let light = lights.directional_lights[0];
    let view_z = (view.view_from_world * s.world_position).z;
    let facing = max(0.,dot(n, light.direction_to_light));
    var shade = 1.;
    if facing > 0. && (light.flags & mesh_view_types::DIRECTIONAL_LIGHT_FLAGS_SHADOWS_ENABLED_BIT) != 0u {
        shade = shadows::fetch_directional_shadow(0u, s.world_position, s.world_normal, view_z);
    }
    var light_flux = light.color.rgb * (shade * facing);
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
    let sky = lights.ambient_color.rgb * (0.405 + 0.10 * n.y);
    let reflected = s.material.base_color.rgb * (sky + light_flux * 0.31831);
    let bisector = normalize(light.direction_to_light + s.V);
    let glint = max(dot(n, bisector), 0.);
    let lobe = glint*glint*glint*glint;
    let polish = 1. - s.material.perceptual_roughness;
    let glow = light.color.rgb * (shade * facing * (0.002 + lobe * (0.002 + 0.05*polish*polish*lobe)));
    return vec4((reflected + glow) * view.exposure, 1.);
}

@fragment
fn fragment(v: VertexOutput, @builtin(front_facing) front: bool) -> FragmentOutput {
    // Leaf and blade normals describe the lit volume around a shoot. A
    // reversed triangle should not redirect diffuse light away from the sky.
    var opaque = v;
    opaque.color.a = 1.;
    let leaf = v.color.a < 0.99999;
    var surface = pbr_input_from_standard_material(opaque, front || leaf);
    let world = v.world_position.xyz;
#ifdef MAY_DISCARD
    // Compile out discard entirely for opaque ground, walls and actors.
    // This lets the GPU finish their depth tests before shading the trees.
    if v.color.a < 0. {
        let fringe = step(1.5, -v.color.a);
        let bend = -v.color.a - 1. - fringe;
        let rest = world - vec3(1., -0.21, 0.23) * bend;
        // Crossing two differently scaled sprays hides planar streaks. The
        // first lies along the bough, the other threads behind it.
        let uv = vec2(rest.x + 0.38 * rest.z, rest.y - 0.34 * rest.z);
        let across = vec2(rest.z - 0.42 * rest.x, -rest.y + 0.58 * rest.x);
        let pixels = 0.5 * view.viewport.w * view.clip_from_view[1][1] * v.position.w;
        let mip = log2(125. / max(1., pixels));
        let a = textureSampleLevel(leafage, leaf_filter, uv * 0.245, mip).rg;
        let b = textureSampleLevel(leafage, leaf_filter, across * 0.148, mip - 0.72).rg;
        let n = normalize(v.world_normal);
        let side = smoothstep(-0.35, 0.35, abs(n.z) - abs(n.x));
        let marks = mix(a, b, 0.90 - 0.80 * side);
        let rim = 1. - abs(dot(n, surface.V));
        // Leave a darker heart where branches overlap. The thinnest parts of
        // the crown break up first, especially against a bright strip of sky.
        if marks.r < 0.34 + 0.25 * rim + 0.13 * fringe { discard; }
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
    let vapor = textureSampleLevel(clouds, sky_filter, upwind * weather.w + weather.xy, 2.).r;
    let cloud = 1. - smoothstep(0.43, 0.74, vapor);
    let stain = 0.82 + 0.20 * base + 0.14 * floor(grain * 4.) * 0.33 + 0.095 * (stroke - 0.5);
    let fleck = smoothstep(0.79, 0.89, 0.5 * base + 0.35 * grain + 0.15 * stroke);
    let light = mix(vec3(0.50, 0.64, 0.82), vec3(1.07, 1.03, 0.96), cloud);
    let albedo = surface.material.base_color.rgb * light * stain + fleck * vec3(0.09,0.063,0.04);
    // Light reaches beneath the canopy only in irregular shafts. Give the
    // first turn a cool recess even when the distant shadow cascade ends.
    if abs(world.x) < 155. && world.z > -80. && world.z < -5.9 {
        let inside = (1. - smoothstep(125., 155., abs(world.x))) * (1. - smoothstep(58., 80., -world.z));
        let forest = inside * smoothstep(5.9, 11.6, -world.z);
        let portico = inside * smoothstep(6.4, 10., -world.z) * (1. - smoothstep(17., 23., -world.z));
        let shade = forest * (1. - smoothstep(7., 21., world.y));
        // A sliver of sky crosses the root wall and the first landing.
        let slit = abs(-world.z - 14.87 + world.x * 0.46 + world.y * 0.37);
        let broken = 0.53 * base + 0.47 * wash(world.xz * 0.72 + world.yy * 0.4);
        let spill = 1. - smoothstep(0.24, 1.95, slit + 0.54*broken);
        let shaft = smoothstep(0.52, 0.8, cloud + 0.16 * base) * 0.48 + spill*(0.85 + broken);
        surface.material.perceptual_roughness -= 0.21 * shade * broken;
        let canopy = vec3(0.48, 0.70, 0.79) + shaft;
        let paint = mix(albedo, mix(albedo,vec3(dot(albedo,vec3(0.26,0.64,0.1))),0.26) * canopy, shade);
        surface.material.base_color = vec4(paint * (1. - 0.29 * portico), 1.);
    } else {
        surface.material.base_color = vec4(albedo, 1.);
    }
    if (v.color.a > 1.9) {
        // The swell and upper lip follow wind.wgsl. Energy breaks into
        // ladders of foam across shallow rocks as the shoal comes up.
        let travel = world.xz + vec2(0.44, 1.27)*world_seconds;
        let detail = max(0.,log2(0.067 / max(v.position.w,0.0001)));
        let surface_ripple = textureSampleLevel(clouds, sky_filter, travel * vec2(0.061,0.24),detail).rg;
        let chop = textureSampleLevel(clouds, sky_filter, world.zx * vec2(0.73,0.16)
            + vec2(0.33,-0.085)*world_seconds + 0.023*surface_ripple,detail).rg;
        let shoal = v.color.r;
        let wave = world.y + 6.18 + 0.115*(surface_ripple.r-0.44) + 0.062*(chop.r-0.44);
        let lift = smoothstep(-0.14,0.15,wave);
        let sea = mix(vec3(0.004,0.036,0.078),vec3(0.023,0.21,0.20), 0.59*lift+0.41*shoal);
        let fresnel = 1.-clamp(dot(surface.V,surface.N),0.,1.);
        let crest = 0.35*lift + 0.22*surface_ripple.r + 0.47*chop.r + 0.37*shoal;
        let foam = smoothstep(0.86,0.962,crest) * (0.44+0.56*chop.g);
        let sparks = smoothstep(0.78,0.93,surface_ripple.g*chop.g) * lift * (0.4+0.6*chop.r);
        let reflected = vec3(0.028,0.105,0.22) * fresnel*fresnel*(0.41 + 0.72*surface_ripple.g);
        let shine = vec3(0.95,0.79,0.46)*sparks*sparks;
        surface.material.base_color = vec4(mix(sea*light+shine+reflected,vec3(0.53,0.79,0.76),foam),1.);
        surface.material.perceptual_roughness = 0.43;
    }
    var output: FragmentOutput;
    output.color = main_pass_post_lighting_processing(surface, illuminate(surface));
    return output;
}
