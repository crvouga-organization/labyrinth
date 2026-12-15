// The forward pass and the optional camera depth pass use the same
// wind-displaced silhouette. Explicit footprint keeps mip choice stable
// even when early depth has rejected neighbouring fragments.
#import bevy_pbr::mesh_view_bindings::view
@group(#{MATERIAL_BIND_GROUP}) @binding(101) var leafage: texture_2d<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(102) var leaf_filter: sampler;

struct Leaf {
    marks: vec2<f32>,
    rim: f32,
    coverage: f32,
}

fn leaf_at(world: vec3<f32>, normal: vec3<f32>, eye: vec3<f32>, flex: f32, w: f32) -> Leaf {
    let fringe = step(1.5, -flex);
    let bend = -flex - 1. - fringe;
    let rest = world - vec3(1., -0.21, 0.23) * bend;
    // Crossing two differently scaled sprays hides planar streaks. The
    // first lies along the bough, the other threads behind it.
    let uv = vec2(rest.x + 0.38 * rest.z, rest.y - 0.34 * rest.z);
    let across = vec2(rest.z - 0.42 * rest.x, -rest.y + 0.58 * rest.x);
    let pixels = 0.5 * view.viewport.w * view.clip_from_view[1][1] * w;
    let mip = log2(125. / max(1., pixels));
    let a = textureSampleLevel(leafage, leaf_filter, uv * 0.245, mip).rg;
    let b = textureSampleLevel(leafage, leaf_filter, across * 0.148, mip - 0.72).rg;
    let n = normalize(normal);
    let side = smoothstep(-0.35, 0.35, abs(n.z) - abs(n.x));
    let marks = mix(a, b, 0.90 - 0.80 * side);
    let rim = 1. - abs(dot(n, eye));
    let edge = 0.34 + 0.25 * rim + 0.13 * fringe;
    return Leaf(marks, rim, marks.r - edge);
}
