#import bevy_pbr::{
    forward_io::{VertexOutput, FragmentOutput},
    pbr_fragment::pbr_input_from_standard_material,
    pbr_functions::{apply_pbr_lighting, main_pass_post_lighting_processing},
    mesh_view_bindings::globals,
}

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
    var surface = pbr_input_from_standard_material(v, front);
    let world = v.world_position.xyz;
    let q = vec2(world.x + world.z * 0.65, world.y + world.z * 0.74);
    let base = wash(q * 2.3);
    let grain = wash((q + 0.018 * base) * vec2(6., 34.));
    let stroke = pigment(floor((q + 0.007 * grain) * vec2(26., 89.)));
    let cloud = wash(world.xz * 0.065 + vec2(globals.time * 0.022, 0.1));
    let stain = 0.82 + 0.20 * base + 0.14 * floor(grain * 4.) * 0.33 + 0.095 * (stroke - 0.5);
    let fleck = smoothstep(0.79, 0.89, 0.5 * base + 0.35 * grain + 0.15 * stroke);
    let light = mix(vec3(0.78, 0.84, 0.93), vec3(1.07, 1.02, 0.96), smoothstep(0.23,0.61,cloud));
    let albedo = surface.material.base_color.rgb * light * stain + fleck * vec3(0.09,0.063,0.04);
    surface.material.base_color = vec4(albedo, 1.);
    var output: FragmentOutput;
    output.color = main_pass_post_lighting_processing(surface, apply_pbr_lighting(surface));
    return output;
}
