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
    let sky = lights.ambient_color.rgb * (0.42 + 0.11 * n.y)
        * (vec3(1.) - enclosure * vec3(0.87,0.69,0.49));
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
#ifdef VERTEX_UVS_A
    // UV0 is constant in material family across each surveyed face. Keep
    // derivatives uniform and the wind / skinning variants texture-free.
    let family = u32(floor(v.uv.x));
    let canvas = select(0u,family,family==5u || family==7u);
    let paint = pigment_surface(canvas, world, normalize(v.world_normal),
        surface.material.base_color.rgb, vec3(1.), 2. * fract(v.uv.x), v.uv.y, 0.);
    let finish = glaze(select(family,0u,family==12u),world,surface.N,paint,2.*fract(v.uv.x),v.uv.y,
        distance(view.world_position.xyz,world));
    surface.material.base_color = vec4(finish.dye,1.);
    surface.N = finish.normal;
    surface.material.perceptual_roughness = finish.roughness;
#endif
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
    if abs(world.x) < 14. && world.z > -56. && world.z < -5.9 {
        let inside = (1. - smoothstep(9., 14., abs(world.x))) * (1. - smoothstep(51., 56., -world.z));
        let forest = inside * smoothstep(5.9, 11.6, -world.z);
        let portico = inside * smoothstep(6.4, 10., -world.z) * (1. - smoothstep(17., 23., -world.z));
        let local_altitude = world.y - survey.w;
        let shade = forest * (1. - smoothstep(7., 21., local_altitude));
        // A sliver of sky crosses the root wall and the first landing.
        let slit = abs(-world.z - 14.87 + world.x * 0.46 + local_altitude * 0.37);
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
#ifdef VERTEX_UVS_A
    if (family == 12u) {
        // UV0 contains the surveyed stream velocity in Bevy space. Two
        // overlapping parcels fade before flow distortion can stretch them.
        let current = vec2((v.uv.x - 12.5)*8.,v.uv.y);
        let strength = clamp(length(current)*0.66,0.,1.);
        let wind = vec2(0.82,0.40);
        let velocity = current + 0.09 * wind;
        let t0 = fract(world_seconds * 0.45);
        let t1 = fract(t0 + 0.5);
        let footprint = max(0.0001, view.viewport.w * view.clip_from_view[1][1]
            * v.position.w * max(0.12, abs(surface.V.y)));
        let mip = log2(116./footprint);
        let a = textureSampleLevel(clouds,sky_filter,
            (world.xz-velocity*(t0-0.5)/0.45)*0.118, mip).rg;
        let b = textureSampleLevel(clouds,sky_filter,
            (world.xz-velocity*(t1-0.5)/0.45)*0.118+vec2(0.37,0.16), mip).rg;
        let ribbon = mix(b,a,1.-abs(2.*t0-1.));
        let slope = (ribbon-vec2(0.5))*(0.14+0.23*strength);
        let n = normalize(vec3(slope.x,1.,slope.y));
        let ray = reflect(-surface.V,n);
        let glint = smoothstep(0.965,1.,dot(ray,sun))*cloud;
        let rim = 1.-clamp(dot(surface.V,n),0.,1.);
        let eddy = smoothstep(0.65,0.86,ribbon.y)*strength;
        let green = mix(albedo,vec3(0.23,0.39,0.39)*light,0.11+0.56*rim*rim);
        surface.N = n;
        surface.material.base_color = vec4(green+light*(glint*0.51+eddy*0.18),1.);
        surface.material.perceptual_roughness=0.39;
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
        let body = sea * light * (0.64 + 0.51*swell.r + 0.31*ripple.r);

        // The reflected ray meets the same cloud deck as the sky. A broad
        // cool rim gives way to small warm flashes towards the sun.
        let ray = reflect(-surface.V,n);
        let sky_uv = (world.xz + ray.xz * (weather.z-world.y)/max(0.10,ray.y)) * weather.w + weather.xy;
        let bank = textureSampleLevel(clouds, sky_filter, sky_uv, max(3.,level+0.4)).r;
        let haze = (1.-smoothstep(0.,0.56,ray.y)) + smoothstep(0.44,0.67,bank)*0.55;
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
        surface.material.base_color = vec4(mix(water,vec3(0.49,0.72,0.66)*light,foam),1.);
        surface.material.perceptual_roughness = 0.43;
    }
    var output: FragmentOutput;
    output.color = main_pass_post_lighting_processing(surface, illuminate(surface));
    return output;
}
