// MILLm101. Linear colour relative to the vertex paint, plus water uptake.
// Import pigment_surface in the fragment shader. Derivatives require uniform
// flow. Supply rest coordinates in metres for anything that can move.
@group(#{MATERIAL_BIND_GROUP}) @binding(106) var pigment_tiles: texture_2d_array<f32>;
@group(#{MATERIAL_BIND_GROUP}) @binding(107) var pigment_filter: sampler;
@group(#{MATERIAL_BIND_GROUP}) @binding(111) var scans: texture_2d_array<f32>;

struct Finish {
    dye: vec3<f32>,
    normal: vec3<f32>,
    roughness: f32,
}

// The page determines grain, fractures and small relief. The survey
// determines rock colour, moisture, shade and how much the path is used.
// Derivatives live outside divergent flow so adjacent faces can pick
// different records without sampling the entire bank at a shared edge.
fn glaze(id: u32, pos: vec3<f32>, n: vec3<f32>, base: vec3<f32>,
         occlusion: f32, damp: f32, distance: f32, traffic: f32) -> Finish {
    let a = abs(n);
    let flat = a.y >= max(a.x,a.z);
    var across = select(vec3(1.,0.,0.), vec3(0.,0.,1.), a.x > a.z && !flat);
    var up = select(vec3(0.,1.,0.), vec3(0.,0.,-1.), flat);
    var scale = vec2(4.);
    var slot = 0;
    var strength = 0.84;
    var bend = vec2(0.13,0.075);
    var relief = 0.96;
    switch id {
        case 1u: { // Exposed native rock
            slot = select(3,2,flat);
            scale = vec2(6.9,6.2);
            bend = vec2(0.21,0.17);
        }
        case 2u: { slot = 9; strength = 0.68; scale = vec2(3.45); }
        case 3u: { slot = select(0,6,flat); scale = vec2(3.75,3.15); bend = vec2(0.04,0.015); }
        case 4u, 8u: {
            slot = 7;
            if id == 8u {
                let t = across;
                across = up;
                up = -t;
            }
            scale = vec2(3.2,1.73);
            bend = vec2(0.12,0.012);
            strength = 0.91;
        }
        case 6u, 14u: {
            slot = select(5,4,base.g > base.r * 0.89);
            scale = vec2(3.08);
            strength = select(0.71,0.79,slot == 4);
        }
        case 9u: { // Massive quarried blocks. Don't draw small bricks on their faces.
            slot = select(3,2,flat);
            scale = select(vec2(6.75,5.2),vec2(3.8),flat);
            bend = vec2(0.084,0.042);
            strength = 0.85;
            relief = 1.03;
        }
        case 10u: { slot = 8; scale = vec2(1.74,2.84); bend = vec2(0.045,0.075); }
        case 11u: { slot = 2; scale = vec2(2.46); strength=0.81; }
        default: { slot = -1; }
    }
    let plane = vec2(dot(pos,across),-dot(pos,up)) / scale;
    let uv = pigment_cut(plane,bend);
    let dx = dpdx(uv);
    let dy = dpdy(uv);
    // A worn path exposes smaller stones through a fringe of broken soil.
    // A shared vertex carries the wear on both sides of a tile boundary.
    // Differentiate the unwrapped coordinates before choosing a material.
    let track = pos.xz / vec2(2.18, 1.95);
    let drift = pigment_drift(track * 1.7);
    let slabs = track + drift * vec2(0.16, 0.12);
    let sx = dpdx(slabs);
    let sy = dpdy(slabs);
    if slot < 0 { return Finish(base,n,0.92); }

    let paving = smoothstep(0.23, 0.65, traffic + 0.32*drift.x + 0.12*drift.y);
    var plate = vec4(0.);
    if paving < 1. {
        plate = textureSampleGrad(scans, pigment_filter, uv, 2*slot, dx,dy);
    }
    if paving > 0. {
        let stone = textureSampleGrad(scans, pigment_filter, slabs, 12, sx,sy);
        plate = mix(plate,stone,paving);
        strength = mix(strength, 0.86, paving);
    }
    let wet = damp * (0.44+0.80*plate.a);
    let glaze_color = max(vec3(0.07),1.+strength*(plate.rgb*2.-1.));
    let leak = clamp(occlusion,0.,1.) * vec3(0.72,0.59,0.45);
    let dye = base * glaze_color * (1.-leak) * (1.-wet*vec3(0.56,0.42,0.32));
    var finish = Finish(dye,n,0.92-0.12*wet);
    if distance < 58. {
        var m = vec4(0.);
        if paving < 1. {
            m = textureSampleGrad(scans, pigment_filter, uv, 2*slot+1, dx,dy);
        }
        if paving > 0. {
            let cobbles = textureSampleGrad(scans, pigment_filter, slabs, 13, sx,sy);
            m = mix(m,cobbles,paving);
        }
        let slope = m.xy*2.-1.;
        let k = (1.-smoothstep(25.,58.,distance))*relief;
        let grad = across*slope.x + up*slope.y;
        finish.normal = normalize(n + k*(grad - n*dot(n,grad)));
        finish.roughness = clamp(0.92 + k*(0.36*m.b-0.31) - 0.25*wet,0.44,0.98);
    }
    return finish;
}

fn pigment_pair(walls: vec4<f32>, top: vec2<f32>, replace_a: bool, replace_b: bool) -> vec4<f32> {
    return vec4(select(walls.xy, top, replace_a), select(walls.zw, top, replace_b));
}

// Vary block lengths and the spread of knots along the grain. A smooth
// change of scale keeps the joints and fibres continuous across a repeat.
fn pigment_drift(uv: vec2<f32>) -> vec2<f32> {
    let phase = uv.x * vec2(0.379, 0.271) + uv.y * vec2(0.113, -0.389);
    let t = abs(2.0 * fract(phase) - 1.0);
    return t * t * (3.0 - 2.0 * t) - 0.5;
}

fn pigment_cut(uv: vec2<f32>, variation: vec2<f32>) -> vec2<f32> {
    return uv + variation * pigment_drift(uv);
}

// IDs are constant per triangle. Contact is the fraction occluded, not
// visibility. Contact, damp and wear all default to zero. Light is linear.
fn pigment_surface(id: u32, world: vec3<f32>, normal: vec3<f32>,
    base: vec3<f32>, light: vec3<f32>, contact: f32, damp: f32, wear: f32) -> vec3<f32> {
    let n = abs(normal);
    let face = select(world.xy, world.zy, n.x > n.z);
    let plane = select(face, world.xz, n.y >= max(n.x, n.z));
    var uv = plane / 3.2;
    var broad = uv * vec2(0.621, 0.743);
    var top = world.xz / 3.87;
    var balance = 0.5;
    var layer = i32(id) - 1;
    switch id {
        case 1u: { // Bedrock. Two oblique cuts follow folded beds through a slope.
            uv = vec2(world.x + 0.62 * world.z, world.y + 0.35 * world.z) / 3.2;
            broad = vec2(world.z - 0.54 * world.x, world.y + 0.42 * world.x) / 4.9;
            let fold = pigment_drift(uv + 0.59 * broad);
            uv += fold * vec2(0.19, 0.16);
            broad += fold.yx * vec2(0.14, 0.12);
            top += fold * 0.18;
        }
        case 2u: { // Lime render or poured concrete
            let spread = pigment_drift(uv);
            uv += spread * vec2(0.19, 0.064);
            broad -= spread * vec2(0.12, 0.052);
            balance = 0.50 + 0.76 * spread.x;
        }
        case 3u: { // 300 mm courses, lime wash at a separate scale
            uv = pigment_cut(plane / vec2(3.6, 2.4), vec2(0.16, 0.010));
            broad = plane / vec2(6.9, 5.1);
            balance = 0.24;
        }
        case 4u: { // Long timber
            uv = pigment_cut(plane / vec2(2.56, 1.28), vec2(0.28, 0.045));
        }
        case 5u: { uv = plane / 0.54; } // sawn end
        case 6u: { // Yard. The coarse shingle crosses the fine wash.
            uv = world.xz / 2.56;
            broad = 0.52 * uv + 0.27 * vec2(uv.y, -uv.x);
            let bank = pigment_drift(uv);
            uv += 0.31 * bank;
            broad -= 0.16 * bank.yx;
            balance = 0.50 + 0.58 * bank.x;
        }
        case 7u: { uv = plane / 0.72; } // woven cloth
        case 8u: { // Upright timber uses the same long cut, grain along Y.
            uv = pigment_cut(plane.yx / vec2(2.56, 1.28), vec2(0.28, 0.045));
            layer = 3;
        }
        default: {}
    }
    // Differentiate the unwrapped coordinates before branching on the ID.
    var coords = vec4(uv, broad + vec2(0.317, 0.143));
    var dx = dpdx(coords);
    var dy = dpdy(coords);
    let top_dx = dpdx(top);
    let top_dy = dpdy(top);
    let incident = light * (vec3(1.0) - clamp(contact, 0.0, 1.0) * vec3(0.63, 0.54, 0.43));
    if id == 0u || id > 8u { return base * incident; }

    var detail = 1.0;
    if id == 1u {
        // Each dot is projected area relative to a face-on view. On a
        // sloping shelf both wall cuts can collapse, so keep the best two
        // of three and exchange gradients with their coordinates.
        let a = abs(dot(normal, vec3(-0.62, -0.35, 1.0))) * 0.8146251;
        let b = abs(dot(normal, vec3(1.0, -0.42, 0.54))) * 0.8253478;
        let replace_a = a <= b && a <= n.y;
        let replace_b = b < a && b <= n.y;
        let area = vec2(select(a, n.y, replace_a), select(b, n.y, replace_b));
        let least = min(n.y, min(a, b));
        let weights = area * min(vec2(1.0), (area - least) * 16.0);
        let sum = weights.x + weights.y;
        balance = weights.y / max(sum, 0.0001);
        detail = min(1.0, 40.0 * sum); // vanish only at an exact three-way tie
        coords = pigment_pair(coords, top, replace_a, replace_b);
        dx = pigment_pair(dx, top_dx, replace_a, replace_b);
        dy = pigment_pair(dy, top_dy, replace_a, replace_b);
    }
    var ink = textureSampleGrad(pigment_tiles, pigment_filter, coords.xy, layer, dx.xy, dy.xy);
    if id <= 3u || id == 6u {
        let wash_layer = select(layer, 1, id == 3u);
        let wash = textureSampleGrad(pigment_tiles, pigment_filter,
            coords.zw, wash_layer, dx.zw, dy.zw);
        // Favour the darker of two eroded cuts locally. Keep the contrast of
        // the brush when mixing, and a neutral mean at the last mip.
        let bias = 1.16 * balance * (1.0 - balance);
        let k = clamp(balance + bias * (wash.a - ink.a), 0.0, 1.0);
        ink = mix(ink, wash, k);
        ink = vec4((ink.rgb - 0.5) * (1.0 + 1.19 * k * (1.0 - k)), ink.a - 0.5) * detail + 0.5;
    }

    let wet = clamp(damp, 0.0, 1.0);
    let rub = clamp(wear, 0.0, 1.0);
    let uptake = wet * (0.47 + 0.62 * ink.a) * (1.0 - 0.36 * rub);
    let darken = vec3(1.0) - uptake * vec3(0.52, 0.42, 0.34);
    var finish = mix(2.0 * ink.rgb, vec3(1.26, 1.18, 1.07), 0.49 * rub);
    if id <= 3u {
        // Salt left along the local evaporation front. No world-height band.
        let edge = max(0.0, 1.0 - 7.0 * abs(wet + 0.22 * ink.a - 0.56));
        finish += vec3(0.46, 0.42, 0.31) * (edge * ink.a);
    }
    return base * max(finish, vec3(0.0)) * incident * darken;
}
