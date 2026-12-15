//! The inclined landing is paved to its outer corners. Beyond it traffic
//! spreads out around the working plate and the centre of the yard.
use super::soil::{Ground, mix, shelter, smooth};
use lab_paint::{Paint, v};
use wire::{Layout, P, height, p, region, terrain::SPACING};

pub(super) const LANDING: f32 = wire::RAMP_END + region::STEP;

pub(super) fn clear(m: &Layout, q: P, reach: f32) -> bool {
    let d = q - m.plate;
    // Include the dressed stone face and the projecting hardware on the
    // 3.6 m shutter. Soft foliage must not occupy the moving opening.
    !m.blocks.iter().any(|b| b.contains(q, reach + 0.13))
        && d.x.abs().max(d.z.abs()) > m.half_plate + reach
        && q.dist(m.food) > 0.5 + reach
        && q.dist(m.barrel) > 0.42 + reach
        && q.dist(m.latch) > 0.14 + reach
        && (q.x.abs() > 1.81 + reach || (q.z - wire::GATE).abs() > 0.56 + reach)
}

pub(super) fn distance(m: &Layout, q: P) -> f32 {
    let d = q - m.plate;
    let x = (d.x.abs() - m.half_plate).max(0.);
    let z = (d.z.abs() - m.half_plate).max(0.);
    q.x.abs().min(x.hypot(z))
}

pub(super) fn ground(m: &Layout, q: P) -> Ground {
    let shade = shelter(q, &m.blocks);
    let ramp = smooth(LANDING + 0.5 - q.z);
    let wear = ramp.max(smooth((2.05 - distance(m, q)) / 1.32)) * (1. - 0.79 * shade);
    Ground::at(m.seed, q, shade, wear)
}

pub(super) fn floor(b: &mut Paint, m: &Layout) {
    // Share the half-metre vertices, including the breaks in grade at
    // both ends of the ramp. Only the lighting normal crosses those joins.
    const ROW: u32 = (28. / SPACING) as u32 + 1;
    b.surface(14);
    for j in 0..=((56. - wire::terrain::NORTH) / SPACING) as u32 {
        let z = wire::terrain::NORTH + j as f32 * SPACING;
        let y = height(m.seed, z);
        let rise = height(m.seed, z + SPACING) - height(m.seed, z - SPACING);
        let normal = v(0., 2. * SPACING, -rise).normalize();
        let ramp = smooth((LANDING + 1. - z) * 0.5);
        for i in 0..ROW {
            let x = i as f32 * SPACING - 14.;
            let bed = ground(m, p(x, z));
            let damp = 0.46 * bed.soil.moisture + 0.19 * bed.soil.flood + 0.23 * bed.shade;
            let clay = mix(0xc99963, 0x896747, damp);
            let stone = mix(clay, 0xae9a80, ramp);
            let grass = mix(0xa09349, 0x647b3e, bed.growth());
            let base = mix(grass, stone, bed.wear);
            b.exposure(0.28 * bed.shade, damp, 0.5 * bed.wear);
            let k = b.len() as u32;
            b.point(v(x, y, z), normal, bed.pigment(base));
            // Family 14 exposes the existing filtered cobbles under traffic.
            b.colors[k as usize][3] += 0.75 * bed.wear * (0.46 + 0.54 * ramp);
            if i > 0 && j > 0 {
                let a = k - ROW - 1;
                b.indices.extend([a, a + 1, k, a, k, k - 1]);
            }
        }
    }
    b.surface(0);
}
