#import bevy_pbr::{
    forward_io::{Vertex, VertexOutput},
    mesh_functions,
    skinning,
    view_transformations::position_world_to_clip,
}

@group(#{MATERIAL_BIND_GROUP}) @binding(100) var<uniform> world_seconds: f32;

// A painted alpha mask weights individual tips. The same material also draws
// the stone and characters, whose vertices keep their full, rigid alpha.
@vertex
fn vertex(v: Vertex) -> VertexOutput {
    var out: VertexOutput;
#ifdef SKINNED
    // The skeleton already carries the world transform. Apply it once to
    // both the silhouette and its lighting, as in Bevy's mesh vertex pass.
    let model = skinning::skin_model(v.joint_indices, v.joint_weights, v.instance_index);
    var normal = skinning::skin_normals(model, v.normal);
#else
    let model = mesh_functions::get_world_from_local(v.instance_index);
    var normal = mesh_functions::mesh_normal_local_to_world(v.normal, v.instance_index);
#endif
    var pos = mesh_functions::mesh_position_local_to_world(model, vec4(v.position, 1.));
    out.color = v.color;
#ifdef VERTEX_UVS_A
    out.uv = v.uv;
#endif
    if (v.color.a > 1.9) {
        // Fade each swell over the last resolved wave, before the sparse
        // offshore spans. The fragment shader retains filtered capillaries.
        let a = dot(pos.xz,vec2(0.37,1.184)) + 2.31*world_seconds;
        let b = dot(pos.xz,vec2(0.91,-0.67)) - 1.64*world_seconds;
        let strength = v.color.g * (1. - 0.69*v.color.r);
        pos.y += (0.116*sin(a)+0.061*sin(b))*strength;
        normal = normalize(vec3((-0.044*cos(a)-0.056*cos(b))*strength,1.,(-0.137*cos(a)+0.041*cos(b))*strength));
    } else if (v.color.a < 1.) {
        let advect = pos.x * 0.78 - 3.2 * world_seconds + 0.38 * pos.z;
        let gust = sin(advect + 0.9 * sin(pos.z * 0.52 + world_seconds * 0.71));
        let flutter = sin(advect * 2.65 + pos.z * 3.81 + pos.x * 0.63);
#ifdef MAY_DISCARD
        if (v.color.a < 0.) {
            // The bough takes the broad gust. Tips turn and shiver around it.
            let fringe = step(1., -v.color.a);
            let flex = -v.color.a - fringe;
            let roll = sin(advect * 2.03 + pos.y * 3.8 + pos.x);
            let turn = (roll + flutter) * (0.24 + 0.16 * gust) * flex;
            let bend = flex * (0.11 + 0.16 * gust) + turn * 0.074;
            pos += vec4(1., -0.21, 0.23, 0.) * bend;
            normal = normalize(normal + vec3(bend, turn, -0.36 * turn));
            // Interpolate the exact displacement so ink stays on each leaf.
            out.color.a = -1. - fringe - bend;
        } else
#endif
        {
            let sway = (1. - v.color.a) * (0.10 + 0.135 * gust + 0.033 * flutter);
            pos.x += sway;
            pos.y -= 1.48 * sway * sway;
            pos.z += 0.037 * (1. - v.color.a) * sin(advect * 1.47);
            normal = normalize(normal + vec3(0.23 * sway, 0.75 * sway, 0.));
        }
    }
    out.world_position = pos;
    out.world_normal = normal;
    out.position = position_world_to_clip(pos.xyz);
#ifdef VERTEX_OUTPUT_INSTANCE_INDEX
    out.instance_index = v.instance_index;
#endif
    return out;
}
