#import bevy_pbr::{
    forward_io::{Vertex, VertexOutput},
    mesh_functions,

    view_transformations::position_world_to_clip,
}

@group(#{MATERIAL_BIND_GROUP}) @binding(100) var<uniform> world_seconds: f32;

// A painted alpha mask weights individual tips. The same material also draws
// the stone and characters, whose vertices keep their full, rigid alpha.
@vertex
fn vertex(v: Vertex) -> VertexOutput {
    var out: VertexOutput;
    let model = mesh_functions::get_world_from_local(v.instance_index);
    var pos = mesh_functions::mesh_position_local_to_world(model, vec4(v.position, 1.));
    var normal = mesh_functions::mesh_normal_local_to_world(v.normal, v.instance_index);
    if (v.color.a < 1.) {
        let advect = pos.x * 0.78 - 3.2 * world_seconds + 0.38 * pos.z;
        let gust = sin(advect + 0.9 * sin(pos.z * 0.52 + world_seconds * 0.71));
        let flutter = sin(advect * 2.65 + pos.z * 3.81 + pos.x * 0.63);
        let sway = (1. - v.color.a) * (0.10 + 0.135 * gust + 0.033 * flutter);
        pos.x += sway;
        pos.y -= 1.48 * sway * sway;
        pos.z += 0.037 * (1. - v.color.a) * sin(advect * 1.47);
        normal = normalize(normal + vec3(0.23 * sway, 0.75 * sway, 0.));
    }
    out.world_position = pos;
    out.world_normal = normal;
    out.position = position_world_to_clip(pos.xyz);
    out.color = vec4(v.color.rgb, 1.);
#ifdef VERTEX_OUTPUT_INSTANCE_INDEX
    out.instance_index = v.instance_index;
#endif
    return out;
}
