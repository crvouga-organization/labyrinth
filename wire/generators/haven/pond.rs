//! A shallow fresh pool in a water-retaining hollow. Resolve the lowest
//! spill elevation from the measured drainage, then price the excavation.
use super::{
    format::{BANK, BANK_SIDE, BANK_STEP},
    survey::*,
};
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{P, harbor, haven::FIELD_HALF, p, region::STEP};

pub const APRON: f32 = (BANK_SIDE / 2 * BANK_STEP) as f32;

pub struct Pond {
    pub centre: P,
    pub stage: f32,
    pub radius: f32,
    pub bank: Vec<u8>,
}

// Priority-Flood, Barnes, Lehman & Mulla (2014). Each popped key is the
// lowest possible outlet for the newly enclosed upstream vertices.
fn spill(land: &Land) -> Vec<i32> {
    let mut stage = vec![i32::MAX; N];
    let mut queue = BinaryHeap::new();
    let height = |i: usize| (land.cells[i].y * 1000.).round() as i32;
    for (i, s) in land.cells.iter().enumerate() {
        if rim(i) || !s.dry {
            stage[i] = height(i);
            // Only outlets touching dry land enter the queue. The island
            // survey has a submerged outer rim.
            if !rim(i) && neighbors(i).iter().any(|&j| land.cells[j].dry) {
                queue.push(Reverse((stage[i], i)));
            }
        }
    }
    while let Some(Reverse((h, i))) = queue.pop() {
        for j in neighbors(i) {
            if stage[j] == i32::MAX {
                stage[j] = h.max(height(j));
                queue.push(Reverse((stage[j], j)));
            }
        }
    }
    stage
}

fn clear(q: P, field: P) -> bool {
    let d = q - field;
    (d.x.abs() - FIELD_HALF.x)
        .max(0.)
        .hypot((d.z.abs() - FIELD_HALF.z).max(0.))
        >= APRON + 2.
}

fn candidates(land: &Land, access: &[u32], fields: &[(i64, usize)]) -> Vec<(i64, usize)> {
    let outlet = spill(land);
    let risk =
        Sum::from(|i| i64::from(!land.cells[i].dry || land.cells[i].reserved || i == land.start));
    let mut sites = Vec::new();
    let n = BANK_SIDE / 2;
    for z in n..H - n {
        for x in n..W - n {
            let i = z * W + x;
            let bed = land.cells[i];
            if access[i] == BLOCKED || bed.y < harbor::SEA + 1. || risk.over(i, 12, 12) != 0 {
                continue;
            }
            let q = point(i);
            let mut low = f32::INFINITY;
            let mut high = f32::NEG_INFINITY;
            let mut sum = 0.;
            let mut wet = 0.;
            for (x, z) in [(16, 0), (15, 6), (11, 11), (6, 15)] {
                for (u, v) in [(x, z), (z, -x), (-x, -z), (-z, x)] {
                    let s = land.cells[i.wrapping_add_signed(u + W as isize * v)];
                    low = low.min(s.y);
                    high = high.max(s.y);
                    sum += s.y;
                    wet += s.moisture;
                }
            }
            let Some(&(haul, _)) = fields.iter().find(|&&(_, j)| clear(q, point(j))) else {
                continue;
            };
            let depth = (outlet[i] as f32 * 0.001 - bed.y).clamp(0., 2.);
            let supply = bed.runoff + bed.flood + bed.moisture + wet / 16.;
            let work =
                0.69 * (high - low) + (bed.y - low).max(0.) + 0.4 * (sum / 16. - bed.y).abs();
            let price = work - 1.35 * depth - 1.55 * supply + if bed.ridge { 3.5 } else { 0. };
            sites.push(((price * 1_000_000.).round() as i64 + haul, i));
        }
    }
    sites.sort_unstable();
    sites
}

// A shortest-path envelope removes excess relief without cutting old
// cliffs. An edge costs the original step or one safe stride, whichever
// is larger. Solve in millimetres so both the slope check and the consumer
// see the same terrain after packing.
fn erode(profile: &mut [i32; BANK], natural: &[i32; BANK]) {
    let mut front = BinaryHeap::from(
        (0..BANK)
            .map(|i| Reverse((profile[i], i)))
            .collect::<Vec<_>>(),
    );
    let max_step = (STEP * 480.).round() as i32 - 2;
    while let Some(Reverse((h, i))) = front.pop() {
        if profile[i] != h {
            continue;
        }
        for (inside, j) in [
            (i % BANK_SIDE != 0, i.wrapping_sub(1)),
            (i % BANK_SIDE + 1 < BANK_SIDE, i + 1),
            (i >= BANK_SIDE, i.wrapping_sub(BANK_SIDE)),
            (i + BANK_SIDE < BANK, i + BANK_SIDE),
        ] {
            if !inside {
                continue;
            }
            let limit = max_step.max((natural[i] - natural[j]).abs());
            if profile[j] > h + limit {
                profile[j] = h + limit;
                front.push(Reverse((h + limit, j)));
            }
        }
    }
}

impl Pond {
    fn form(land: &Land, centre: usize) -> Option<Self> {
        let q = point(centre);
        let bed = land.cells[centre];
        let radius = 22. + 1.35 * bed.moisture + 0.95 * bed.runoff + 0.45 * bed.flood;
        let mut rim = APRON;
        let mut sum = 0.;
        let mut low = f32::INFINITY;
        let mut count = 0;
        for k in 0..BANK {
            let (i, dist) = delta(centre, k);
            let s = land.cells[i];
            if !s.dry || s.reserved || i == land.start {
                rim = rim.min(dist);
            }
            if (dist - radius * 1.3).abs() < STEP {
                count += 1;
                sum += s.y;
                low = low.min(s.y);
            }
        }
        let blend = radius + 3.8;
        if rim < radius * 1.30 + 3.0 {
            return None;
        }
        let stage =
            (0.46 * (sum / count as f32) + 0.34 * low + 0.20 * bed.y - 0.24).min(bed.y + 0.58);
        if stage < harbor::SEA + 1.16 {
            return None;
        }
        let mut natural = [0i32; BANK];
        let mut contour = [0i32; BANK];
        let mut minimum = [0i32; BANK];
        let mut wetness = [0u8; BANK];
        for k in 0..BANK {
            let (i, dist) = delta(centre, k);
            let s = land.cells[i];
            // Intruding bedrock leaves peninsulas. Moist channels erode
            // notches. The guaranteed flooded core is always wadeable.
            let intrusion =
                1.75 * (s.y - stage) + 5.1 * (bed.moisture - s.moisture) - 2.65 * s.runoff;
            let shore = dist - radius + intrusion.clamp(-3.5, 3.5);
            let floor = stage + (shore * 0.133).clamp(-0.62 - 0.16 * s.moisture, 0.72);
            let t = ((rim - dist) / (rim - blend)).clamp(0., 1.);
            let wet = (1. - shore / 9.).clamp(0., 1.) * t;
            wetness[k] = (wet * wet * (3. - 2. * wet) * 255.).round() as u8;
            natural[k] = (s.y * 1000.).round() as i32;
            contour[k] =
                natural[k] + ((floor - s.y) * t * t * (3. - 2. * t) * 1000.).round() as i32;
            minimum[k] = if dist >= rim {
                natural[k]
            } else if (radius + 4. ..=radius * 1.3).contains(&dist) {
                (1000. * (stage + 0.04)).round() as i32
            } else if dist < radius - 4. {
                (1000. * (stage - 0.78)).round() as i32
            } else {
                i32::MIN / 4
            };
        }
        // Resolve the bank grade into the neighbouring cells. Restore
        // the fixed ground, shallow bed and closed crest as lower bounds
        // and propagate the required fill back along the same edges.
        erode(&mut contour, &natural);
        for (h, lo) in contour.iter_mut().zip(minimum) {
            *h = -(*h).max(lo);
        }
        erode(&mut contour, &natural);
        let mut bank = Vec::with_capacity(3 * BANK);
        let mut ground = [0f32; BANK];
        for k in 0..BANK {
            let (i, dist) = delta(centre, k);
            let s = land.cells[i];
            let mm = -contour[k] - natural[k];
            if mm.abs() > 32000 || (dist >= rim && mm != 0) {
                return None;
            }
            let y = s.y + 0.001 * mm as f32;
            if (radius + 4. ..=radius * 1.30).contains(&dist) && y <= stage
                || dist < radius - 4. && !(0.001..0.8).contains(&(stage - y))
            {
                return None;
            }
            // An easy wading pool must not leave a new cliff along the
            // old bank. Compare every modified edge after quantisation.
            for (step, step2, exists) in
                [(1, 1, k % BANK_SIDE != 0), (W, BANK_SIDE, k >= BANK_SIDE)]
            {
                if exists {
                    let previous = (s.y - land.cells[i - step].y).abs();
                    let rise = (y - ground[k - step2]).abs();
                    if rise > (0.48 * STEP).max(previous + 0.001) {
                        return None;
                    }
                }
            }
            ground[k] = y;
            bank.extend((mm as i16).to_le_bytes());
            bank.push(wetness[k]);
        }
        Some(Self {
            centre: q,
            stage,
            radius,
            bank,
        })
    }

    pub fn fit<T>(
        land: &mut Land,
        access: &[u32],
        fields: &[(i64, usize)],
        inspect: impl Fn(&Land, &[u32], &Self, P) -> Option<T>,
    ) -> (Self, P, T, Vec<u32>) {
        let sites = candidates(land, access, fields);
        let mut closed = 0;
        let mut attempted = Vec::new();
        for &(_, centre) in &sites {
            // Test distinct hollows, avoiding repeated fits within a
            // previously rejected pool's own flooded core.
            if attempted.iter().any(|&(q, r)| point(centre).dist(q) < r) {
                continue;
            }
            let Some(pond) = Self::form(land, centre) else {
                continue;
            };
            closed += 1;
            // A water-filled hollow must not cut the only cart route.
            let mut original = Vec::with_capacity(BANK);
            let mut damp = vec![false; N];
            for (k, raw) in pond.bank.chunks_exact(3).enumerate() {
                let (i, _) = delta(centre, k);
                original.push(land.cells[i].y);
                land.cells[i].y += i16::from_le_bytes([raw[0], raw[1]]) as f32 * 0.001;
                damp[i] = raw[2] > 0;
            }
            let cart = land.access(|i| !damp[i]);
            if let Some(&(_, field)) = fields
                .iter()
                .find(|&&(_, j)| cart[j] != BLOCKED && clear(pond.centre, point(j)))
            {
                let walk = land.access(|_| true);
                if walk[centre] != BLOCKED {
                    land.grades();
                    if let Some(use_plan) = inspect(land, &walk, &pond, point(field)) {
                        return (pond, point(field), use_plan, walk);
                    }
                    attempted.push((pond.centre, pond.radius - 4.));
                }
            }
            for (k, y) in original.into_iter().enumerate() {
                land.cells[delta(centre, k).0].y = y;
            }
        }
        panic!(
            "island {} needs a viable stand pair after pond and farm allocation ({} sites, {closed} graded bowls, {} parcels)",
            land.seed,
            sites.len(),
            fields.len()
        );
    }
}

fn delta(centre: usize, k: usize) -> (usize, f32) {
    let x = (k % BANK_SIDE) as isize - (BANK_SIDE / 2) as isize;
    let z = (k / BANK_SIDE) as isize - (BANK_SIDE / 2) as isize;
    let d = p(x as f32, z as f32).len() * STEP;
    (centre.wrapping_add_signed(x + z * W as isize), d)
}

#[cfg(test)]
#[test]
fn grading_follows_the_safe_slope_and_leaves_existing_cliffs() {
    let i = BANK / 2;
    let mut old = [0; BANK];
    let mut profile = [4000; BANK];
    profile[i] = 0;
    erode(&mut profile, &old);
    let step = (STEP * 480.).round() as i32 - 2;
    assert_eq!(profile[i + 1], step);
    assert_eq!(profile[i + 2], step * 2);
    assert_eq!(profile[i + 6], 4000);
    old[i] = 6000;
    let mut cliff = old;
    erode(&mut cliff, &old);
    assert_eq!(cliff, old);
}

#[cfg(test)]
#[test]
fn lowering_one_saddle_changes_the_hollows_lowest_outlet() {
    let mut land = Land {
        cells: vec![Cell::default(); N],
        start: N / 2,
        seed: 0,
        ways: vec![(N / 2, 0)],
    };
    let i = land.start;
    land.cells[i].dry = true;
    for j in neighbors(i) {
        land.cells[j].y = 3.;
        land.cells[j].dry = true;
    }
    assert_eq!(spill(&land)[i], 3000);
    land.cells[i + 1].y = 0.5;
    assert_eq!(spill(&land)[i], 500);
}
