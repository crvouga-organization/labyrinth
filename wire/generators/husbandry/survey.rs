//! The same half-metre floor used by the streets. A worker must be able
//! to plant a whole foot between a tree, a wall and the waterline.
use std::{cmp::Reverse, collections::BinaryHeap};
use wire::{
    Block, P, grove, harbor, haven, inlet,
    lanes::{DIRECTIONS, STEP, STOP},
    p, port, region, regrowth, stock,
    terrain::town,
    tracks, valley,
};

// One quarter of the daylight budget at walking pace bounds the search
// for local grazing and daily water, leaving time for work and the return.
const HALF: usize = (wire::DUSK / wire::HZ / 4) as usize * 2;
pub const W: usize = 2 * HALF + 1;
pub const N: usize = W * W;
const CLEARANCE: f32 = stock::BODY_RADIUS + STEP * std::f32::consts::FRAC_1_SQRT_2;
pub const NO_PATH: u32 = u32::MAX;

#[derive(Clone)]
pub struct Land {
    pub seed: u64,
    pub farm: P,
    origin: P,
    pub crop_side: f32,
    pub y: Vec<f32>,
    pub exits: Vec<u8>,
    pub shade: Vec<u8>,
    pub wear: Vec<u8>,
}

pub struct Paths {
    pub effort: Vec<u32>,
    pub direction: Vec<u8>,
}

pub fn next(i: usize, d: u8) -> usize {
    let (x, z) = DIRECTIONS[d as usize];
    i.wrapping_add_signed(z as isize * W as isize + x as isize)
}

impl Paths {
    pub fn walk(&self, from: usize) -> impl Iterator<Item = usize> + '_ {
        assert_ne!(self.effort[from], NO_PATH, "unreachable rural stop");
        std::iter::successors(Some(from), |&i| {
            let d = self.direction[i];
            (d != STOP).then(|| next(i, d))
        })
    }
}

pub fn wet(seed: u64, q: P, ground: f32) -> Option<f32> {
    haven::site(seed)
        .pond_stage(q)
        .or_else(|| inlet::water(seed, q))
        .filter(|&y| y > ground)
}

impl Land {
    pub fn at(&self, i: usize) -> P {
        self.origin + p((i % W) as f32 - HALF as f32, (i / W) as f32 - HALF as f32) * STEP
    }

    pub fn index(&self, q: P) -> usize {
        let r = (q - self.origin) * (1. / STEP);
        assert!(
            r.x.abs().max(r.z.abs()) < HALF as f32,
            "island {} outside daily range",
            self.seed
        );
        (r.z.round() + HALF as f32) as usize * W + (r.x.round() + HALF as f32) as usize
    }

    pub fn rect(&self, q: P, half: P) -> impl Iterator<Item = usize> + use<> {
        let r = (q - self.origin) * (1. / STEP);
        let line = |x: f32, pad: f32| {
            let x = x + HALF as f32;
            (x - pad / STEP).ceil() as usize..=(x + pad / STEP).floor().min((W - 1) as f32) as usize
        };
        let x = line(r.x, half.x);
        line(r.z, half.z).flat_map(move |z| x.clone().map(move |k| z * W + k))
    }

    pub fn circle(&mut self, q: P, radius: f32) {
        let pad = radius + CLEARANCE;
        for i in self.rect(q, p(pad, pad)) {
            if self.at(i).dist(q) <= pad {
                self.y[i] = f32::INFINITY;
            }
        }
    }

    fn tree(&mut self, q: P, radius: f32, crown: f32) {
        if radius > 0. {
            self.circle(q, radius);
        }
        // Light available at the grass is an approximation from the
        // projected canopy, including understorey and overlapping crowns.
        for i in self.rect(q, p(crown, crown)) {
            let shade = (1. - self.at(i).dist(q) / crown).max(0.);
            self.shade[i] = self.shade[i].saturating_add((shade * 255.) as u8);
        }
    }

    /// Keep the same survey budget. When adjacent slopes cannot support
    /// a fold, look towards the actual grassland without losing the sill
    /// or either end of the crop. All coordinates stay on the walking grid.
    pub fn origins(seed: u64, town: P) -> impl Iterator<Item = P> {
        let site = haven::site(seed);
        let farm = site.farm;
        let reach = (HALF - 2) as f32 * STEP;
        let axis = |field: f32, half: f32, sill: f32, pasture: f32| {
            let lo = (field + half).max(sill) - reach;
            let hi = (field - half).min(sill) + reach;
            assert!(lo <= hi, "island {seed} outside daily range");
            ((0.5 * (field + pasture) / STEP).round() * STEP).clamp(lo, hi)
        };
        let grass = p(
            axis(farm.x, haven::FIELD_HALF.x, town.x, site.plain.x),
            axis(farm.z, haven::FIELD_HALF.z, town.z, site.plain.z),
        );
        let d = town - farm;
        (d.x.abs().max(d.z.abs()) <= reach)
            .then_some(farm)
            .into_iter()
            .chain((farm != grass).then_some(grass))
    }

    pub fn survey(seed: u64, origin: P) -> Self {
        let farm = haven::site(seed).farm;
        // Reserve the drier working margin on the less productive side
        // of the holding. Weigh the first drills along their full length,
        // including drainage, existing traffic and the cost of steep land.
        let yield_on = |side: f32| {
            let mut total = 0.;
            for offset in 1..=3 {
                for dz in -19..=19 {
                    let q = farm + p(side * offset as f32, dz as f32);
                    let soil = inlet::soil(seed, q);
                    let grade = (port::floor(seed, q + p(0.5, 0.))
                        - port::floor(seed, q - p(0.5, 0.)))
                    .abs();
                    let wet = (1. - soil.flood) * (0.5 + 0.5 * soil.moisture);
                    total += soil.fertility * wet * (1. - tracks::wear(seed, q)) / (1. + grade);
                }
            }
            total
        };
        let crop_side = if yield_on(1.) > yield_on(-1.) {
            1.
        } else {
            -1.
        };
        let mut land = Self {
            seed,
            farm,
            origin,
            crop_side,
            y: vec![0.; N],
            exits: vec![0; N],
            shade: vec![0; N],
            wear: vec![0; N],
        };
        let mut blocks = port::buildings(seed);
        blocks.extend_from_slice(valley::walls(seed));
        // Kitchen holdings keep their own gates and tenants. A fallow
        // garden still occupies its parcel in the street register.
        if let Some(records) = town::history(seed) {
            blocks.extend(records.holdings.iter().map(|h| Block {
                center: h.center,
                half: h.half,
                top: 0.,
            }));
        }
        for b in blocks {
            for i in land.rect(b.center, b.half + p(CLEARANCE, CLEARANCE)) {
                land.y[i] = f32::INFINITY;
            }
        }
        let (x0, z0) = region::key(land.at(0));
        let (x1, z1) = region::key(land.at(N - 1));
        for x in x0 - 1..=x1 + 1 {
            for z in z0 - 1..=z1 + 1 {
                for t in grove::trees(seed, (x, z)) {
                    land.tree(t.pos, t.radius() * grove::FLARE, t.height * 0.31);
                }
                for &t in regrowth::in_tile(seed, (x, z)) {
                    land.tree(
                        t.pos,
                        t.solid_radius(),
                        regrowth::form(t.model).radius * t.scale,
                    );
                }
            }
        }
        let bridge = town::bridge(seed);
        let floor = |q: P| {
            let y = port::floor(seed, q);
            if y <= harbor::SEA + 0.23
                || valley::works(seed, q)
                || (!bridge.contains(q, 0.) && wet(seed, q, y).is_some())
            {
                f32::INFINITY
            } else {
                y
            }
        };
        // A half-cell diagonal is 35 cm. Sample all four corners against
        // the centre, including the town's bridge slab at a river crossing.
        let corners: Vec<_> = (0..N).map(|i| floor(land.at(i) - p(0.25, 0.25))).collect();
        for i in 0..N {
            let q = land.at(i);
            let d = q - farm;
            let in_beds = d.x.abs() < haven::FIELD_HALF.x && d.z.abs() < haven::FIELD_HALF.z;
            if (i % W == 0 || i % W == W - 1 || !(W..N - W).contains(&i))
                || in_beds && !(-wire::husbandry::PASSING_WIDTH..=0.).contains(&(d.x * crop_side))
                || !land.y[i].is_finite()
            {
                land.y[i] = f32::INFINITY;
                continue;
            }
            let y = floor(q);
            if !y.is_finite()
                || [i, i + 1, i + W, i + W + 1]
                    .into_iter()
                    .any(|k| (corners[k] - y).abs() > 0.28)
            {
                land.y[i] = f32::INFINITY;
                continue;
            }
            land.y[i] = y;
            land.wear[i] = (255. * tracks::wear(seed, q).max(town::wear(seed, q))) as u8;
        }
        land.link();
        land
    }

    pub fn link(&mut self) {
        for i in 0..N {
            self.exits[i] = 0;
            if !self.y[i].is_finite() {
                continue;
            }
            for (d, &(x, z)) in DIRECTIONS.iter().enumerate() {
                let j = next(i, d as u8);
                if d >= 4
                    && (!self.y[i.wrapping_add_signed(x as isize)].is_finite()
                        || !self.y[i.wrapping_add_signed(W as isize * z as isize)].is_finite())
                {
                    continue;
                }
                let run = if d < 4 {
                    STEP
                } else {
                    STEP * std::f32::consts::SQRT_2
                };
                if (self.y[i] - self.y[j]).abs() <= run * 0.68 {
                    self.exits[i] |= 1 << d;
                }
            }
        }
    }

    // Reverse Dijkstra, with cost in equivalent millimetres. The grade
    // term charges for braking with a load as well as climbing. A well
    // trodden path is cheaper than fresh sod under otherwise equal loads.
    pub fn paths(&self, starts: impl IntoIterator<Item = usize>) -> Paths {
        let mut effort = vec![NO_PATH; N];
        let mut direction = vec![STOP; N];
        let mut pending = BinaryHeap::new();
        for start in starts {
            assert!(
                self.exits[start] != 0,
                "island {} blocked destination {:?}",
                self.seed,
                self.at(start)
            );
            effort[start] = 0;
            pending.push(Reverse((0, start)));
        }
        while let Some(Reverse((cost, i))) = pending.pop() {
            if cost != effort[i] {
                continue;
            }
            for d in 0..8 {
                if self.exits[i] & (1 << d) == 0 {
                    continue;
                }
                let j = next(i, d);
                let rise = (self.y[i] - self.y[j]).abs();
                let run = if d < 4 {
                    STEP
                } else {
                    STEP * std::f32::consts::SQRT_2
                };
                let grass = 1. - (self.wear[i] as f32 + self.wear[j] as f32) / 510.;
                let walk = run * (1. + 0.25 * grass) + rise * rise * 3.8 / run + 0.64 * rise;
                let updated = cost + (1000. * walk).round() as u32;
                if updated < effort[j] {
                    effort[j] = updated;
                    direction[j] = d ^ 2;
                    pending.push(Reverse((updated, j)));
                }
            }
        }
        Paths { direction, effort }
    }
}
