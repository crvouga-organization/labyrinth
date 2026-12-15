//! Beds, lift lines and coursed stone control where the island's spray
//! collects. One shared pore field feeds runoff, lichen and live damp.
use super::{Material, Tile, brush::*};
use glam::{Vec2, Vec4, vec2, vec4};

const CREVICE: Vec4 = vec4(0.24, 0.33, 0.43, 0.99);
const CHALK: Vec4 = vec4(1.72, 1.65, 1.43, 0.32);
const IRON: Vec4 = vec4(1.15, 0.64, 0.34, 0.68);

// Distance to a broken facet edge and the hardness of its interior.
// Jitter stays inside each cell and the search continues over the seam.
fn cleavage(b: Brush, p: Vec2) -> (f32, f32) {
    let q = p * vec2(7., 13.);
    let ij = q.floor().as_ivec2();
    let mut first = 5.;
    let mut second = 5.;
    let mut hardness = 0.;
    for y in ij.y - 1..=ij.y + 1 {
        for x in ij.x - 1..=ij.x + 1 {
            let mut vein = b.cell(x, y, 7, 13);
            let d = vec2(x as f32, y as f32) + vec2(vein.pick(0.2, 0.8), vein.pick(0.2, 0.8)) - q;
            let range = d.length_squared();
            if range < first {
                second = first;
                first = range;
                hardness = vein.pick(-1., 1.);
            } else if range < second {
                second = range;
            }
        }
    }
    (second - first, hardness)
}

pub fn outcrop(b: Brush, p: Vec2) -> Vec4 {
    let fold = b.fork(1).wash(p, 4, 4);
    let shale = b.fork(2).wash(p, 8, 17);
    let grit = b.fork(3).wash(p, 106, 155);
    // Beds thicken and pinch out. A soft inclusion can open into a long
    // ledge, but a cut through a hard lens should lose the seam altogether.
    let lens = b.fork(7).wash(p, 5, 7);
    let shear = b.fork(8).wash(p, 2, 2);
    let bed = p.y * 5.
        + 0.28 * cycle(p.y + 0.23 * shear)
        + 0.27 * cycle(p.x + 0.14 * shear)
        + 0.53 * fold
        + 0.13 * shale
        + 0.038 * grit;
    let y = phase(bed);
    let seam = y.min(1. - y);
    let hardness = b.fork(4).cell(0, bed.floor() as i32, 1, 5).unit();
    let (edge, plane) = cleavage(
        b.fork(5),
        p + vec2(0.016 * shale, 0.009 * fold + 0.0025 * grit),
    );
    let flake = b.fork(6).wash(p + vec2(0., bed / 5.), 21, 64);
    let mineral = ramp(-0.54, 0.64, fold + 0.53 * plane + 0.32 * shale);
    let mut rock = vec4(0.64, 0.78, 0.87, 0.57).lerp(vec4(1.25, 1.12, 0.85, 0.34), mineral);
    let soft = 1. - hardness;
    let exposed = ramp(-0.38, 0.39, lens + 0.34 * flake + 0.22 * shear);
    let split = ramp(0.15, 0., edge) * ramp(-0.58, 0.36, shale + soft * 0.4);
    let ledge = ramp(0.078 + 0.11 * soft, 0., seam) * exposed;
    let notch = ramp(0.88, 1., y) * ramp(-0.61, 0.21, flake + shale) * exposed;
    let value = 0.97
        + 0.17 * (hardness - 0.5) * exposed
        + 0.24 * plane
        + 0.14 * grit
        + 0.19 * flake
        + 0.09 * lens;
    rock = tone(rock, value).lerp(CREVICE, (0.85 * ledge + 0.79 * split).min(0.95));
    let chip = ramp(0.12, 0.03, (edge - 0.17).abs()) * ramp(0.37, 0.77, flake + 0.42 * grit);
    rock.lerp(
        CHALK,
        (0.65 * notch + 0.50 * chip + 0.17 * exposed * ramp(0.16, 0.01, (y - 0.76).abs())).min(1.),
    )
}

pub fn render(b: Brush, p: Vec2) -> Vec4 {
    let binder = b.fork(1).wash(p, 4, 6);
    let lime = b.fork(2).wash(p, 17, 12);
    let pores = b.fork(3).wash(p, 118, 143);
    let streak = b.fork(4).wash(p, 56, 4);
    let aggregate = b.fork(5).wash(p, 43, 58);
    // Three lifts over 3.2 m with the first one partly buried.
    let lift = phase(p.y * 3. + 0.32 + 0.033 * lime + 0.012 * aggregate + 0.003 * pores);
    let joint = ramp(0.044, 0., lift.min(1. - lift));
    let stain = 0.65 * binder + 0.39 * lime + 0.34 * streak;
    let crust = ramp(-0.46, -0.30, stain + 0.21 * aggregate + 0.13 * pores);
    let dry = vec4(1.18, 1.11, 0.97, 0.30);
    let wet = vec4(0.56, 0.78, 0.88, 0.79);
    let mix = wet.lerp(dry, 0.39 * crust + 0.61 * ramp(-0.74, 0.59, stain));
    let value = 0.94 + 0.15 * lime + 0.12 * pores + 0.135 * aggregate + 0.10 * streak;
    let pit = ramp(-0.71, -0.96, pores + 0.24 * aggregate);
    let color = tone(mix, value).lerp(CREVICE, (0.62 * joint + 0.56 * pit).min(1.));
    color.lerp(
        CHALK,
        ramp(0.93, 0.99, lift) * 0.25 + ramp(0.66, 0.85, aggregate) * 0.26,
    )
}

pub fn courses(b: Brush, p: Vec2) -> Vec4 {
    let chips = b.fork(1).wash(p, 80, 87);
    let tool = b.fork(2).wash(p, 34, 24);
    let lime = b.fork(3).wash(p, 12, 15);
    let sand = b.fork(4).wash(p, 195, 164);
    let v = 8. * p.y + 0.32 + 0.080 * lime + 0.025 * tool + 0.020 * chips;
    let row = v.floor() as i32;
    let mut course = b.fork(5).cell(0, row, 1, 8);
    let count = course.pick(5., 9.) as i32;
    let u = count as f32 * p.x + course.pick(0., 1.) + 0.091 * lime + 0.019 * chips;
    let stone = course.cell(u.floor() as i32, 0, count, 1);
    // Dimensions are in course heights, 0.30 m each. Irregular clipped
    // corners keep deep mortar visible where a chisel has broken through.
    let dx = (0.5 - (phase(u) - 0.5).abs()) * 12. / count as f32;
    let dy = 0.5 - (phase(v) - 0.5).abs();
    let corner = 0.064 + 0.068 * stone.fork(1).unit() + 0.067 * tool;
    let d = dx.min(dy).min(0.72 * (dx + dy - corner)) + 0.013 * sand;
    let patina = stone.unit() * 0.6 + 0.17 * lime + 0.18 * tool + 0.20;
    let rock =
        vec4(0.61, 0.82, 0.98, 0.55).lerp(vec4(1.42, 1.15, 0.84, 0.32), patina.clamp(0., 1.));
    let value = 0.79 + 0.42 * stone.fork(2).unit() + 0.15 * chips + 0.11 * sand + 0.093 * tool;
    let lip = ramp(0.155, 0.056, d) * ramp(-0.25, 0.37, phase(v) - 0.45 * phase(u));
    let block = tone(rock, value).lerp(CHALK, 0.61 * lip);
    let mortar = tone(CREVICE, 1.26 + 0.31 * sand + 0.30 * tool);
    mortar.lerp(block, ramp(0.019, 0.066, d))
}

// Water starts at a porous cut. Heavy iron and green staining trail down,
// leaving a paler, irregular evaporative edge along the run.
pub(super) fn runoff(tile: &mut Tile, b: Brush, count: usize) {
    let mut r = b.fork(103);
    for _ in 0..count {
        let p = r.point();
        if tile.at(p).w < 0.73 {
            continue;
        }
        let extent = r.pick(10., 76.);
        let radius = r.pick(2., 10.);
        let rust = r.pick(0., 1.) < 0.30;
        let stain = if rust {
            IRON
        } else {
            vec4(0.35, 0.55, 0.50, 0.87)
        };
        for _ in 0..4 {
            let flow = vec2(r.pick(-2., 2.), -extent * r.pick(0.15, 0.53));
            let offset = vec2(r.pick(-radius, radius), r.pick(-1.0, 2.));
            tile.stamp(
                p + flow + offset,
                flow,
                r.pick(0.24, 0.70) * radius,
                |q, ink| {
                    let rim = (q.y + 0.12 * cycle(1.3 * q.x)).abs() + q.x * 0.24;
                    let fade = ramp(1., -0.57, q.x) * ramp(-1., -0.76, q.x);
                    let salt = ramp(0.31, 0., (rim - 0.64).abs());
                    *ink = ink
                        .lerp(stain, 0.58 * fade * ramp(0.83, 0.07, rim))
                        .lerp(CHALK, 0.18 * salt * fade);
                },
            );
        }
    }
}

fn lichen(tile: &mut Tile, b: Brush, bed: bool) {
    let mut r = b.fork(104);
    for _ in 0..if bed { 120 } else { 39 } {
        let p = r.point();
        if tile.at(p).w < 0.55 {
            continue;
        }
        // The maintained limework has smaller, paler colonies than the
        // exposed cliff. Keep the ochre accents on the old rock.
        let size = r.pick(2.4, if bed { 11. } else { 6. });
        let ochre = r.pick(0., 1.) < 0.31 && bed;
        let skin = if ochre {
            vec4(1.62, 1.12, 0.43, 0.65)
        } else {
            vec4(0.88, 1.21, 0.58, 0.71)
        };
        let tint = tone(skin, r.pick(0.70, 0.96));
        // Lobes grow away from the same porous nucleus. Frayed margins
        // stay pale and the older, overlapped centres darken.
        tile.stroke(p, Vec2::X * size, 0.69 * size, CREVICE, 0.7);
        for _ in 0..32 {
            let d = r.direction();
            let reach = r.pick(0.10, 1.16);
            let core = p + d * size * reach * vec2(1.1, 0.64);
            let radius = r.pick(0.12, 0.51) * size;
            let lobe = tone(tint, 0.67 + 0.40 * reach);
            tile.stamp(core, d * radius, 0.66 * radius, |q, ink| {
                let fray = 0.24 * cycle(1.4 * q.y + 0.83 * q.x);
                let edge = q.length_squared() + fray - 0.21 * q.x;
                let color = lobe.lerp(CHALK, 0.62 * ramp(0.24, 0.79, edge));
                *ink = ink.lerp(color, 0.83 * ramp(1., 0.54, edge));
            });
        }
    }
}

pub fn weather(tile: &mut Tile, b: Brush, layer: Material) {
    let bed = layer == Material::Bedrock;
    let mut r = b.fork(100);
    // Narrow dragged strokes follow the dip of the strata or trowel.
    for _ in 0..740 {
        let p = r.point();
        let axis = vec2(1., r.pick(-0.19, 0.19) - if bed { 0.125 } else { 0. }) * r.pick(2., 17.);
        let color = if r.pick(0., 1.) < 0.51 {
            CHALK
        } else {
            CREVICE
        };
        tile.stroke(p, axis, r.pick(0.44, 1.91), color, r.pick(0.09, 0.48));
    }
    runoff(tile, b, if bed { 130 } else { 280 });
    lichen(tile, b, bed);
}
