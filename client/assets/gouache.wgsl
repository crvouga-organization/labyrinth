#import bevy_pbr::{
    forward_io::{VertexOutput, FragmentOutput},
    mesh_view_bindings::{view, lights},
    pbr_fragment::pbr_input_from_standard_material,
    pbr_functions::{apply_pbr_lighting, main_pass_post_lighting_processing},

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
    let base = wash(q * 2.3);
    let grain = wash((q + 0.018 * base) * vec2(6., 34.));
    let stroke = pigment(floor((q + 0.007 * grain) * vec2(26., 89.)));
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
    if (v.color.a > 1.9) {
        let drift = vec2(world_seconds*0.55,world_seconds*0.32);
        let ripples = wash(world.xz*vec2(2.3,5.)-drift);
        let foam = wash(world.zx*vec2(3.,1.6)+drift*1.6);
        let nearshore = v.color.r;
        let trough = 0.14+0.76*smoothstep(-0.12,0.11,world.y+6.18+0.04*foam);
        let sea = mix(vec3(0.012,0.092,0.165),vec3(0.052,0.425,0.421),0.38*trough+0.60*nearshore);
        let rim = 1. - max(0.,dot(surface.V,surface.N));
        let tip = smoothstep(1.26,1.46, 0.44*foam+0.41*ripples+0.34*trough+nearshore*0.88);
        let spec = smoothstep(0.70,0.84,0.55*ripples+0.45*foam)*trough;
        let shine = vec3(0.27,0.48,0.59)*rim*rim+vec3(0.92,0.83,0.58)*spec;
        surface.material.base_color = vec4(mix(sea*light+shine,vec3(0.77,0.93,0.89),tip),1.);
        surface.material.perceptual_roughness = 0.32;
    }
    var output: FragmentOutput;
    output.color = main_pass_post_lighting_processing(surface, apply_pbr_lighting(surface));
    return output;
}
