//! Habitat nuclei compete on one connected least-cost surface. Growth
//! follows moisture and shelter, while open grazing prefers drier benches.
use super::{
    format::{MASK, MASK_SIDE, MASK_STEP},
    pond::Pond,
    survey::*,
};
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{P, harbor, haven::FIELD_HALF, p, region::STEP};

const STRIDE: usize = MASK_STEP / (STEP as usize);
const WIDTH: usize = (W - 1) / STRIDE + 1;
const ROWS: usize = (H - 1) / STRIDE + 1;
const SITES: usize = WIDTH * ROWS;
pub const CORE: usize = 20_000;
/// Landscape area before planting. Keep room for trunks plus walking
/// clearance in the forest and for outcrops on both types of ground.
/// The integrated collision survey still measures CORE after planting.
pub const REQUIRED: [usize; 2] = [CORE + CORE / 5, CORE + CORE / 20];
const INNER: usize = CORE.div_ceil(MASK_STEP * MASK_STEP);
const STAND: usize = 80 / MASK_STEP;

fn vertex(i: usize) -> usize {
    (i / WIDTH * W + i % WIDTH) * STRIDE
}
fn at(i: usize) -> P {
    point(vertex(i))
}
fn pixel(centre: usize, i: usize) -> Option<usize> {
    let x = (i % WIDTH) as isize - (centre % WIDTH) as isize + (MASK_SIDE / 2) as isize;
    let z = (i / WIDTH) as isize - (centre / WIDTH) as isize + (MASK_SIDE / 2) as isize;
    let interior = 1..MASK_SIDE as isize - 1;
    (interior.contains(&x) && interior.contains(&z)).then(|| z as usize * MASK_SIDE + x as usize)
}

pub struct Habitat {
    pub centre: P,
    pub mask: Vec<u8>,
    pub area: usize,
}

#[derive(Default, Clone, Copy)]
struct Patch {
    quality: [u16; 2],
    links: u8,
}

const EDGES: [isize; 8] = [
    1,
    WIDTH as isize,
    -1,
    -(WIDTH as isize),
    WIDTH as isize + 1,
    WIDTH as isize - 1,
    -(WIDTH as isize) - 1,
    1 - WIDTH as isize,
];

fn landscape(land: &Land, access: &[u32], pond: &Pond, farm: P, margin: f32) -> Vec<Patch> {
    let mut patches = vec![Patch::default(); SITES];
    let town = wire::inlet::site(land.seed);
    let half = wire::inlet::HALF;
    let clear = |i: usize| {
        let q = point(i);
        let d = q - farm;
        let r = q - town.origin;
        // Roots stop at least one terrain sample outside plots, pool
        // and streets. Adjacent land uses may share a soft edge, but no
        // interpolated core sample can overlap any of those footprints.
        access[i] != BLOCKED
            && !land.cells[i].reserved
            && land.cells[i].grade <= 0.62
            && q.dist(pond.centre) > pond.radius + 4. + margin
            && (d.x.abs() >= FIELD_HALF.x + margin || d.z.abs() >= FIELD_HALF.z + margin)
            && (r.x.abs() >= half.x + margin || r.z.abs() >= half.z + margin)
    };
    let available = Sum::from(|i| i64::from(clear(i)));
    let support = if margin > STEP { 6 } else { 5 };
    for (i, patch) in patches.iter_mut().enumerate() {
        let k = vertex(i);
        if i % WIDTH == 0
            || i % WIDTH + 1 == WIDTH
            || i < WIDTH
            || i >= SITES - WIDTH
            || !clear(k)
            || available.over(k, STRIDE / 2, STRIDE / 2) < support
        {
            continue;
        }
        let s = land.cells[k];
        let sea_spray = (1. - (s.y - harbor::SEA) / 5.).clamp(0., 1.);
        let shade = (0.5 + (land.cells[k - W].y - land.cells[k + W].y) * 0.75).clamp(0., 1.);
        let exposure = 0.40 * sea_spray + 0.28 * s.flood + if s.ridge { 0.48 } else { 0. };
        let wood =
            0.40 + 0.36 * s.moisture + 0.18 * s.cover + 0.16 * shade - 0.38 * s.grade - exposure;
        let open =
            1.02 - 0.45 * (s.moisture - 0.36).abs() - 0.94 * s.grade - 0.20 * shade - exposure;
        patch.quality = [wood, open].map(|x| (1000. * x.clamp(0.03, 1.)).round() as u16);
    }
    // All intermediate edges must admit a walker. Diagonals also
    // need both adjacent patches, so a narrow channel cannot be skipped.
    for i in 0..SITES {
        if patches[i].quality[0] == 0 {
            continue;
        }
        for (d, offset) in EDGES.into_iter().enumerate() {
            let j = i.wrapping_add_signed(offset);
            if patches[j].quality[0] == 0 {
                continue;
            }
            let diagonal = d >= 4;
            if diagonal
                && (patches[i / WIDTH * WIDTH + j % WIDTH].quality[0] == 0
                    || patches[j / WIDTH * WIDTH + i % WIDTH].quality[0] == 0)
            {
                continue;
            }
            let step = (vertex(j) as isize - vertex(i) as isize) / STRIDE as isize;
            let mut last = vertex(i);
            if (0..STRIDE).all(|_| {
                let next = last.wrapping_add_signed(step);
                let passable = land.run(last, next, &clear).is_some();
                last = next;
                passable
            }) {
                patches[i].links |= 1 << d;
            }
        }
    }
    patches
}

/// Rank the whole stand around each candidate. Retain separated alternatives
/// when one of the best sites would monopolise a narrow stretch of land.
fn nuclei(patches: &[Patch], kind: usize) -> Vec<(u32, usize)> {
    let mut scores = Vec::new();
    for (i, patch) in patches.iter().enumerate() {
        if patch.links.count_ones() < 6 {
            continue;
        }
        let x = i % WIDTH;
        let z = i / WIDTH;
        let mut rank = 0;
        for row in z.saturating_sub(STAND)..=(z + STAND).min(ROWS - 1) {
            for col in x.saturating_sub(STAND)..=(x + STAND).min(WIDTH - 1) {
                let j = row * WIDTH + col;
                if patches[j].links == 0 {
                    continue;
                }
                let d2 = x.abs_diff(col).pow(2) + z.abs_diff(row).pow(2);
                if d2 < STAND * STAND {
                    let w = 100 * (STAND * STAND - d2) / (STAND * STAND);
                    rank += (250 + patches[j].quality[kind] as u32) * w as u32;
                }
            }
        }
        scores.push((rank / ((8 / MASK_STEP) as u32).pow(2), i));
    }
    scores.sort_unstable_by_key(|&(score, i)| (Reverse(score), i));
    let mut out = Vec::new();
    for (rank, i) in scores {
        if out.iter().all(|&(_, j)| at(i).dist(at(j)) >= 44.) {
            out.push((rank, i));
            if out.len() == 36 {
                break;
            }
        }
    }
    out
}

fn compete(
    patches: &[Patch],
    origin: [usize; 2],
    target: [usize; 2],
    fringe: bool,
) -> [Vec<u8>; 2] {
    let mut assigned = vec![false; SITES];
    let mut fronts = origin.map(|i| BinaryHeap::from([Reverse((0u32, i))]));
    let mut masks = [(); 2].map(|_| vec![0u8; MASK]);
    let mut claimed = [0usize; 2];
    loop {
        let growing = [0, 1].map(|k| !fronts[k].is_empty() && claimed[k] < target[k]);
        if !growing[0] && !growing[1] {
            break;
        }
        let k = usize::from(
            !growing[0] || growing[1] && claimed[1] * target[0] < claimed[0] * target[1],
        );
        let Reverse((cost, i)) = fronts[k].pop().unwrap();
        if assigned[i] {
            continue;
        }
        let Some(slot) = pixel(origin[k], i) else {
            continue;
        };
        claimed[k] += 1;
        assigned[i] = true;
        let tail = target[k] - claimed[k];
        let margin = (target[k].saturating_sub(INNER) / 6).min(3500 / (MASK_STEP * MASK_STEP));
        masks[k][slot] = if !fringe || tail >= margin {
            255
        } else {
            (48 + 207 * tail / margin) as u8
        };
        for (d, offset) in EDGES.into_iter().enumerate() {
            if patches[i].links & (1 << d) == 0 {
                continue;
            }
            let j = i.wrapping_add_signed(offset);
            if assigned[j] {
                continue;
            }
            let resistance = 2750 - (patches[i].quality[k] as u32 + patches[j].quality[k] as u32);
            let run = if d < 4 { 100 } else { 141 };
            fronts[k].push(Reverse((cost + run * resistance, j)));
        }
    }
    masks
}

fn area(mask: &[u8], centre: P, access: &[u32]) -> usize {
    let span = (MASK_SIDE / 2 * MASK_STEP) as f32;
    let mut total = 0;
    for j in 0..MASK_SIDE - 1 {
        for i in 0..MASK_SIDE - 1 {
            let k = j * MASK_SIDE + i;
            let [a, b, c, d] =
                [k, k + 1, k + MASK_SIDE, k + MASK_SIDE + 1].map(|v| u32::from(mask[v]));
            if a.max(b).max(c).max(d) <= 204 {
                continue;
            }
            let base = centre + p((i * MASK_STEP) as f32 - span, (j * MASK_STEP) as f32 - span);
            let s = STRIDE as u32;
            for x in 0..s {
                for z in 0..s {
                    let weight = ((s - x) * a + x * b) * (s - z) + ((s - x) * c + x * d) * z;
                    let q = base + p(x as f32, z as f32) * STEP;
                    if weight > 204 * s * s && index(q).is_some_and(|v| access[v] != BLOCKED) {
                        total += (STEP as usize).pow(2);
                    }
                }
            }
        }
    }
    total
}

/// Upper bound before competing for any bays. At 2 m survey vertices
/// between 4 m samples, a single missing neighbour reduces the bilinear
/// weight to at most 0.75. Count only vertices that could exceed 0.8.
/// A stand grows through one connected component of viable roots.
fn capacities(patches: &[Patch]) -> [usize; 2] {
    const {
        assert!(STRIDE == 2);
    }
    let mut labels = vec![0usize; SITES];
    let mut component = Vec::new();
    let mut largest = [0usize; 2];
    for i in 0..SITES {
        if labels[i] != 0 || patches[i].links == 0 {
            continue;
        }
        component.clear();
        component.push(i);
        labels[i] = i;
        let mut head = 0;
        while head < component.len() {
            let j = component[head];
            head += 1;
            for (d, step) in EDGES.into_iter().enumerate() {
                if patches[j].links & (1 << d) == 0 {
                    continue;
                }
                let k = j.wrapping_add_signed(step);
                if labels[k] == 0 {
                    labels[k] = i;
                    component.push(k);
                }
            }
        }
        let mut samples = 0;
        for &j in &component {
            let e = labels[j + 1] == i;
            let n = labels[j + WIDTH] == i;
            samples += 1
                + usize::from(e)
                + usize::from(n)
                + usize::from(e && n && labels[j + WIDTH + 1] == i);
        }
        let area = samples * (STEP as usize).pow(2);
        if area > largest[1] {
            largest[1] = area;
        }
        if largest[1] > largest[0] {
            largest.swap(0, 1);
        }
    }
    largest
}

pub fn fit(land: &Land, access: &[u32], pond: &Pond, farm: P) -> Option<[Habitat; 2]> {
    // First try wider verges. When physical boundaries fragment the
    // stands, let five of nine soil samples support an edge patch with
    // its root on accessible ground one terrain step from the road.
    [MASK_STEP as f32, STEP].into_iter().find_map(|margin| {
        let patches = landscape(land, access, pond, farm, margin);
        stands(land, access, pond, farm, &patches)
    })
}

fn stands(
    land: &Land,
    access: &[u32],
    pond: &Pond,
    farm: P,
    patches: &[Patch],
) -> Option<[Habitat; 2]> {
    let bounds = capacities(patches);
    if bounds[0] < REQUIRED[0] || bounds[0] < REQUIRED[0] + REQUIRED[1] && bounds[1] < REQUIRED[1] {
        eprintln!(
            "island {}: field {farm:?} and pond {:?} leave connected stand limits {bounds:?} m²",
            land.seed, pond.centre
        );
        return None;
    }
    let sites = patches.iter().filter(|s| s.links != 0).count();
    let [woods, plain] = [0, 1].map(|k| nuclei(patches, k));
    let mut options = Vec::new();
    for &(a, i) in &woods {
        for &(b, j) in &plain {
            let distance = at(i).dist(at(j));
            if distance >= 90. {
                let separation = (distance.min(220.) * 18_000.).round() as u32;
                options.push((Reverse(a + b + separation), [i, j]));
            }
        }
    }
    options.sort_unstable();
    // Reserve space for each interior first. Woodland uses slightly more
    // of the remaining area because connected paths weave around trunks.
    let spare = sites.saturating_sub(2 * INNER);
    let extra = spare * 55 / 100;
    let unit = MASK_STEP * MASK_STEP;
    let target = [
        (INNER + extra).min(50_000 / unit),
        (INNER + spare - extra).min(45_000 / unit),
    ];
    // Compare the same stand candidates first. When no viable allocation
    // leaves room for a broad fringe, divide land by the space required
    // for each use. Interpolation still softens the four-metre perimeter.
    let forest = sites * REQUIRED[0] / REQUIRED.iter().sum::<usize>();
    let compact = [
        forest.min(50_000 / unit),
        (sites - forest).min(45_000 / unit),
    ];
    let mut candidate = None;
    let mut best = [0, 0];
    for (budget, fringe) in [(target, true), (compact, false)] {
        for &(_, origin) in &options {
            let masks = compete(patches, origin, budget, fringe);
            let size = [0, 1].map(|k| area(&masks[k], at(origin[k]), access));
            if rank(size) > rank(best) {
                best = size;
                let [f, g] = masks;
                candidate = Some([
                    Habitat {
                        centre: at(origin[0]),
                        mask: f,
                        area: size[0],
                    },
                    Habitat {
                        centre: at(origin[1]),
                        mask: g,
                        area: size[1],
                    },
                ]);
            }
            if best[0] >= 26_000 && best[1] >= 21_500 {
                break;
            }
        }
        if rank(best).0 {
            return candidate;
        }
    }
    eprintln!(
        "island {}: {sites} clear patches around field {farm:?}, best forest/pasture {best:?} m²",
        land.seed
    );
    None
}

fn rank([forest, grass]: [usize; 2]) -> (bool, usize) {
    (
        forest >= REQUIRED[0] && grass >= REQUIRED[1],
        forest.min(grass),
    )
}

#[test]
fn two_equal_gross_areas_can_leave_too_little_room_between_trunks() {
    let balanced = [REQUIRED[0] - STEP as usize * STEP as usize, REQUIRED[0]];
    assert!(rank(REQUIRED) > rank(balanced));
    assert!(!rank([REQUIRED[0], REQUIRED[1] - 1]).0);
    assert!(rank([REQUIRED[0], REQUIRED[0]]) > rank(REQUIRED));
}

#[test]
fn disconnected_slopes_cannot_share_their_edge_samples() {
    let mut patches = vec![Patch::default(); SITES];
    let i = 2 * WIDTH + 2;
    // Four contiguous patches form a 3 × 3 set of two-metre samples.
    patches[i].links = 0b0011;
    patches[i + 1].links = 0b0110;
    patches[i + WIDTH].links = 0b1001;
    patches[i + WIDTH + 1].links = 0b1100;
    // The next pair is beside them but separated by a steep bank.
    patches[i + 2].links = 0b0010;
    patches[i + WIDTH + 2].links = 0b1000;
    let area = (STEP as usize).pow(2);
    assert_eq!(capacities(&patches), [9 * area, 3 * area]);
}
