#import bevy_pbr::{
    forward_io::{VertexOutput, FragmentOutput},
    pbr_fragment::pbr_input_from_standard_material,
    pbr_functions::{apply_pbr_lighting, main_pass_post_lighting_processing},

}

@group(#{MATERIAL_BIND_GROUP}) @binding(100) var<uniform> world_seconds: f32;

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
    let q = vec2(world.x + world.z * 0.65, world.y + world.z * 0.74);
    let base = wash(q * 2.3);
    let grain = wash((q + 0.018 * base) * vec2(6., 34.));
    let stroke = pigment(floor((q + 0.007 * grain) * vec2(26., 89.)));
    let cloud = wash(world.xz * 0.065 + vec2(world_seconds * 0.022, 0.1));
    let stain = 0.82 + 0.20 * base + 0.14 * floor(grain * 4.) * 0.33 + 0.095 * (stroke - 0.5);
    let fleck = smoothstep(0.79, 0.89, 0.5 * base + 0.35 * grain + 0.15 * stroke);
    let light = mix(vec3(0.78, 0.84, 0.93), vec3(1.07, 1.02, 0.96), smoothstep(0.23,0.61,cloud));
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
    var output: FragmentOutput;
    output.color = main_pass_post_lighting_processing(surface, apply_pbr_lighting(surface));
    return output;
}
