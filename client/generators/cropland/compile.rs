//! Fit the farm beds and pond to the playable survey. Linked only by the
//! workshop. The client loads the finished stands by world ID.
use lab_paint::cropland as format;
mod plants;
#[cfg(test)]
mod tests;

use format::Fit;
use lab_paint::Dice;
use plants::{CABBAGE, FORMS, GLINT, REED, RUSSET, STUBBLE, WATER, WHEAT};
use wire::{P, basin, haven, husbandry, inlet, p, region, terrain::town, tracks, worlds};

const WHITE: [u8; 3] = [200; 3];

fn root(seed: u64, q: P) -> [f32; 3] {
    [q.x, region::height(seed, q.x, q.z) - 0.045, -q.z]
}

fn traffic(seed: u64, q: P) -> f32 {
    tracks::wear(seed, q)
        .max(town::wear(seed, q))
        .max(husbandry::site(seed).wear(q))
}

// A row ends on a headland. Foot traffic through it reduces emergence
// first, then the surviving crop's height. Damp ground stays green longer.
fn growth(damp: f32, fertility: f32, wear: f32, edge: f32) -> (f32, f32) {
    let vigor = (0.13 + 0.51 * damp + 0.48 * fertility - 0.74 * wear - 0.25 * edge).clamp(0., 1.);
    let survival = (0.945 + 0.11 * vigor - 1.98 * wear - 0.39 * edge).clamp(0., 1.);
    (vigor, survival)
}

fn field(seed: u64, beds: &mut [Vec<Fit>; 2]) {
    let site = haven::site(seed);
    let half = haven::FIELD_HALF;
    let working = husbandry::site(seed).crop_side;
    let phase = Dice(seed ^ 0xa775_7d17).r() * std::f32::consts::TAU;
    // The grain drills are close together along the working lane. Leave
    // a footway before the outer beds of greens and short russet grain.
    for (side, fixed) in [-1., 1.].into_iter().zip(beds) {
        // Keep the farmer's reaching hand close to the productive drill.
        // The other bed absorbs the passing width over its first 12 drills.
        let margin = if side == working {
            0.
        } else {
            husbandry::PASSING_WIDTH
        };
        for row in 0..22 {
            let r = row as f32;
            let (species, x, marks) = if row < 13 {
                (
                    WHEAT,
                    0.97 + r * (0.84 + r * 0.036) + margin * (1. - r / 12.),
                    if row < 4 { 57 } else { 45 },
                )
            } else {
                (
                    if side < 0. { CABBAGE } else { RUSSET },
                    19. + (r - 13.) * 1.74,
                    39,
                )
            };
            let row_key =
                seed ^ ((row + 1) as u64 * 0x6739_22eb) ^ if side < 0. { 0xd629_a513 } else { 0 };
            let step = (half.z - 0.35) * 2. / marks as f32;
            for i in 0..marks {
                let key = row_key ^ ((i + 1) as u64 * 0x97d4_29a3);
                let mut spacing = Dice(key ^ 0x3132_411d);
                let z = (i as f32 - (marks - 1) as f32 * 0.5 + (spacing.r() - 0.5) * 0.69) * step;
                // A small common drift across neighbouring drills gives the
                // sower room to turn, without closing the miller's approach.
                let drift = 0.19 * (phase + x * 0.36 + z * 0.35).sin()
                    + 0.13 * (phase + z * 0.64 - x * 0.29).sin();
                let spread = if row == 0 { 0.48 } else { 1. };
                let dx = side * (x + spread * (drift + (spacing.r() - 0.5) * 0.43));
                let q = site.farm + p(dx, z);
                if !site.field(q) || (row == 0 && side == working && z.abs() < 0.86) {
                    continue;
                }
                let soil = basin::sample(seed, q.x, q.z).expect("farm outside watershed");
                let land = inlet::soil(seed, q);
                let margin = (half.x - dx.abs()).min(half.z - z.abs());
                let edge = (1. - margin / 2.25).clamp(0., 1.);
                let wear = traffic(seed, q);
                let (vigor, survival) = growth(soil.damp, land.fertility, wear, edge);
                if spacing.r() >= survival {
                    continue;
                }
                let mut shape = Dice(key ^ 0xa27c_c958);
                let (s, c) = (shape.r() * std::f32::consts::TAU).sin_cos();
                let width =
                    (0.92 + 0.33 * shape.r() + vigor * 0.17) * if row == 0 { 0.81 } else { 1. };
                let rise = 0.74 + 0.41 * vigor + 0.26 * shape.r();
                let tone = 178. + 28. * shape.r();
                fixed.push(Fit {
                    model: species + (shape.r() * FORMS as f32) as u16,
                    at: root(seed, q),
                    right: [width * c, width * s],
                    height: if species == RUSSET { 0.85 * rise } else { rise },
                    dye: [
                        (tone + 25. - 40. * vigor) as u8,
                        (tone - 9. + 37. * vigor) as u8,
                        (tone - 19. + 56. * soil.damp) as u8,
                    ],
                });
            }
        }
    }
}

// A hand-sized stand on the working side of the farm stop. The cut
// stubble persists at exactly the same roots when Thing::Harvest hides.
fn sheaf(seed: u64, fixed: &mut Vec<Fit>, harvest: &mut Vec<Fit>) {
    let farm = haven::site(seed).farm;
    let sign = husbandry::site(seed).crop_side;
    let mut dice = Dice(seed ^ 0xc057_b461);
    for (line, x) in [0.485, 0.603].into_iter().enumerate() {
        for i in 0..9 {
            let dx = x + (dice.r() - 0.5) * 0.044;
            let dz = (i as f32 - 4.) * 0.088 + line as f32 * 0.041;
            let fit = Fit {
                model: WHEAT + (i + line as u16 * 3) % FORMS,
                at: root(seed, farm + p(sign * dx, dz)),
                right: [0., 0.67 * sign],
                height: 1.25 + 0.08 * dice.r(),
                dye: WHITE,
            };
            fixed.push(Fit {
                model: STUBBLE,
                ..fit
            });
            harvest.push(fit);
        }
    }
}

fn bank(seed: u64, corner: P, key: u64, fixed: &mut Vec<Fit>) {
    let site = haven::site(seed);
    let mut dice = Dice(key ^ 0x223f_03fb);
    let centre = corner + p(dice.r(), dice.r()) * region::STEP;
    let wet = site.wet(centre);
    let shelter = (0.22 + wet * 0.78 - traffic(seed, centre)).clamp(0., 1.);
    if dice.r() > shelter {
        return;
    }
    // A pair of crowns already carries ten leaves. The wettest stands can
    // carry a third crown without joining into a continuous wall of reeds.
    let crowns = 2 + usize::from(dice.r() < 0.2 * wet);
    for _ in 0..crowns {
        let q = centre + p(dice.r() - 0.5, dice.r() - 0.5) * 1.34;
        let at = root(seed, q);
        let depth = site.water_y - (at[1] + 0.045);
        if !(-0.28..0.15).contains(&depth) || traffic(seed, q) > 0.34 {
            continue;
        }
        let (s, c) = (dice.r() * std::f32::consts::TAU).sin_cos();
        let width = 0.74 + dice.r() * 0.46;
        let damp = site.wet(q);
        fixed.push(Fit {
            model: REED + (dice.r() * FORMS as f32) as u16,
            at,
            right: [width * c, width * s],
            height: 0.84 + 0.52 * damp + 0.38 * dice.r(),
            dye: [(221. - 46. * damp) as u8, 204, (176. + 47. * damp) as u8],
        });
    }
}

fn pond(seed: u64, fixed: &mut Vec<Fit>) {
    let site = haven::site(seed);
    let step = region::STEP;
    let origin = p(
        (site.pond.x / step).round() - 17.,
        (site.pond.z / step).round() - 17.,
    ) * step;
    let water = site.water_y;
    let row = |j: usize| -> [f32; 35] {
        std::array::from_fn(|i| {
            let q = origin + p(i as f32, j as f32) * step;
            water - region::sample(seed, q.x, q.z)
        })
    };
    let mut south = row(0);
    for j in 1..35 {
        let north = row(j);
        for i in 1..35 {
            let q = origin + p((i - 1) as f32, (j - 1) as f32) * step;
            if site.pond_stage(q).is_none() {
                continue;
            }
            let key = seed ^ ((j * 35 + i) as u64 * 0x26ab_713d);
            let panel = [south[i - 1], south[i], north[i], north[i - 1]];
            let lo = panel.into_iter().fold(f32::INFINITY, f32::min);
            let hi = panel.into_iter().fold(f32::NEG_INFINITY, f32::max);
            if hi > -0.28 && lo < 0.15 {
                bank(seed, q, key, fixed);
            }
            if hi <= 0. {
                continue;
            }
            let mut pattern = 0;
            for (k, depth) in panel.into_iter().enumerate() {
                let tone = [0.04, 0.24, 0.60]
                    .into_iter()
                    .filter(|&d| depth >= d)
                    .count();
                pattern |= (tone as u16) << (k * 2);
            }
            fixed.push(Fit {
                model: WATER + pattern,
                at: [q.x, water, -q.z],
                right: [step, 0.],
                height: 1.,
                dye: WHITE,
            });
            let mut ripple = Dice(key ^ 0x1aad_6d32);
            if lo > 0.1 && ripple.r() < 0.43 {
                let at = q + p(ripple.r(), ripple.r()) * step;
                fixed.push(Fit {
                    model: GLINT,
                    at: [at.x, water + 0.012, -at.z],
                    right: [0.49 + ripple.r() * 1.02, 0.],
                    height: 1.,
                    dye: WHITE,
                });
            }
        }
        south = north;
    }
}

fn page(seed: u64) -> [Vec<Fit>; 4] {
    let (mut beds, mut margin, mut harvest) = (Default::default(), Vec::new(), Vec::new());
    field(seed, &mut beds);
    let working = usize::from(husbandry::site(seed).crop_side > 0.);
    sheaf(seed, &mut beds[working], &mut harvest);
    pond(seed, &mut margin);
    let [west, east] = beds;
    [west, east, margin, harvest]
}

// Enclose each stand in its own draw bounds. Rigid roots stay planted.
// Tip displacements are bounded analytically from wind.wgsl at any time.
fn fit(kit: &[format::Model], plots: Vec<Fit>) -> format::Stand {
    let surface = format::assemble(kit, &plots, format::STATIC).unwrap();
    let mut low = [f32::INFINITY; 3];
    let mut high = [f32::NEG_INFINITY; 3];
    for (point, color) in surface.points.iter().zip(&surface.colors) {
        let flex = 1. - color[3];
        let sway = flex * (0.10 + 0.135 + 0.033);
        let down = [sway, 1.48 * sway * sway, 0.037 * flex];
        let up = [sway, 0., 0.037 * flex];
        for i in 0..3 {
            low[i] = low[i].min(point[i] - down[i] - 0.001);
            high[i] = high[i].max(point[i] + up[i] + 0.001);
        }
    }
    format::Stand { low, high, plots }
}

fn append(out: &mut Vec<u8>, body: impl serde::Serialize) {
    let bytes = bincode::serialize(&body).unwrap();
    out.extend(u32::try_from(bytes.len()).unwrap().to_le_bytes());
    out.extend(bytes);
}

pub fn build() {
    let path = std::env::args_os().nth(1).expect("cropland OUTPUT");
    std::fs::write(path, bake()).unwrap();
}

pub fn bake() -> Vec<u8> {
    let mut out = format::MAGIC.to_vec();
    let kit = plants::kit();
    for (index, model) in kit.iter().enumerate() {
        assert!(model.valid(), "invalid plant model {index}");
    }
    append(&mut out, &kit);
    for &seed in worlds::installed() {
        let stands = page(seed).map(|plots| fit(&kit, plots));
        let mut costs = [0; 3];
        for fit in stands[..3].iter().flat_map(|stand| &stand.plots) {
            let group = if fit.model < REED || fit.model == STUBBLE {
                0
            } else if fit.model < GLINT {
                1
            } else {
                2
            };
            costs[group] += kit[fit.model as usize].vertices.len();
        }
        let cost: usize = costs.iter().sum();
        println!("world {seed} field / bank / pond {costs:?}, total {cost}");
        out.extend(seed.to_le_bytes());
        append(&mut out, stands);
    }
    for &seed in worlds::installed() {
        let (fixed, harvest) = format::read(&out[8..], seed).expect("crop, pond and sheaf budgets");
        println!(
            "world {seed} cropland {} fixed vertices + {} removable, {} triangles",
            fixed.iter().map(|p| p.mesh.points.len()).sum::<usize>(),
            harvest.mesh.points.len(),
            (fixed.iter().map(|p| p.mesh.indices.len()).sum::<usize>()
                + harvest.mesh.indices.len())
                / 3
        );
    }
    out.extend(blake3::hash(&out).as_bytes());
    assert!(out.len() <= format::LIMIT, "cropland {} bytes", out.len());
    out
}
