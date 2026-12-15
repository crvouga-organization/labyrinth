#ifdef PREPASS_PIPELINE
#import bevy_pbr::prepass_io::Vertex
#ifdef CUTOUT_DEPTH
#import bevy_pbr::mesh_view_bindings::view
#import "leaf.wgsl"::leaf_at
#endif
#else
#import bevy_pbr::forward_io::Vertex
#ifndef CUTOUT_DEPTH
#import bevy_pbr::forward_io::VertexOutput
#endif
#endif
#import bevy_pbr::{
    mesh_functions,
    skinning,
    view_transformations::position_world_to_clip,
}

@group(#{MATERIAL_BIND_GROUP}) @binding(100) var<uniform> world_seconds: f32;

// A painted alpha mask weights individual tips. The same material also draws
// the stone and characters, whose vertices keep their full, rigid alpha.
struct Motion {
    position: vec4<f32>,
    normal: vec3<f32>,
    color: vec4<f32>,
}

fn motion(v: Vertex) -> Motion {
    var color = v.color;
#ifdef PREPASS_PIPELINE
#ifndef CUTOUT_DEPTH
    var normal = vec3(0.);
#endif
#endif
#ifdef SKINNED
    // The skeleton already carries the world transform. Apply it once to
    // both the silhouette and its lighting, as in Bevy's mesh vertex pass.
    let model = skinning::skin_model(v.joint_indices, v.joint_weights, v.instance_index);
#ifndef PREPASS_PIPELINE
    var normal = skinning::skin_normals(model, v.normal);
#endif
#else
    let model = mesh_functions::get_world_from_local(v.instance_index);
#ifdef VERTEX_NORMALS
    var normal = mesh_functions::mesh_normal_local_to_world(v.normal, v.instance_index);
#endif
#endif
    var pos = mesh_functions::mesh_position_local_to_world(model, vec4(v.position, 1.));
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
            color.a = -1. - fringe - bend;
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
    return Motion(pos,normal,color);
}

#ifdef PREPASS_PIPELINE
#ifdef CUTOUT_DEPTH
struct Canopy {
    @builtin(position) @invariant position: vec4<f32>,
    @location(0) world: vec3<f32>,
    @location(1) normal: vec3<f32>,
    @location(2) flex: f32,
}

@vertex
fn vertex(v: Vertex) -> Canopy {
    let moved = motion(v);
    return Canopy(position_world_to_clip(moved.position.xyz), moved.position.xyz,
        moved.normal, moved.color.a);
}

@fragment
fn silhouette(v: Canopy) {
    if v.flex < 0. {
        let eye = normalize(view.world_position.xyz - v.world);
        let imprint = leaf_at(v.world, v.normal, eye, v.flex, v.position.w);
        if imprint.coverage < 0. { discard; }
    }
}
#else
@vertex
fn vertex(v: Vertex) -> @builtin(position) vec4<f32> {
    return position_world_to_clip(motion(v).position.xyz);
}
#endif
#else
#ifdef CUTOUT_DEPTH
// Keep the colour and silhouette vertex programs invariant for the
// exact depth comparison. Locations match Bevy's forward_io::VertexOutput.
struct VertexOutput {
    @builtin(position) @invariant position: vec4<f32>,
    @location(0) world_position: vec4<f32>,
    @location(1) world_normal: vec3<f32>,
#ifdef VERTEX_UVS_A
    @location(2) uv: vec2<f32>,
#endif
    @location(5) color: vec4<f32>,
#ifdef VERTEX_OUTPUT_INSTANCE_INDEX
    @location(6) @interpolate(flat) instance_index: u32,
#endif
}
#endif
@vertex
fn vertex(v: Vertex) -> VertexOutput {
    let moved=motion(v);
    var out: VertexOutput;
    out.color = moved.color;
#ifdef VERTEX_UVS_A
    out.uv = v.uv;
#endif
    out.world_position = moved.position;
    out.world_normal = moved.normal;
    out.position = position_world_to_clip(moved.position.xyz);
#ifdef VERTEX_OUTPUT_INSTANCE_INDEX
    out.instance_index = v.instance_index;
#endif
    return out;
}
#endif
