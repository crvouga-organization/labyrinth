//! Pick a counter and a place to stand on the same public walking field
//! used by the residents. A skiff additionally needs a navigable approach.
use super::frontage::Frontage;
use std::cell::OnceCell;
use wire::{
    Layout, P,
    commerce::{Berth, Channel},
    harbor, inlet,
    lanes::{self, MARKET, QUAY, Streets},
    p, port, region,
    terrain::town,
};

pub(super) struct Counter {
    pub point: P,
    pub stand: P,
    pub hull: Option<Berth>,
}

pub(super) struct Access {
    pub map: Layout,
    pub streets: Streets<'static>,
    pub freight: Vec<P>,
    pub haul_m: u16,
    frontage: OnceCell<Frontage>,
}

impl Access {
    pub fn survey(seed: u64) -> Self {
        let streets = lanes::streets(seed);
        let mut cell = streets.grid.cell(streets.destination(QUAY)).unwrap();
        let mut freight = vec![streets.grid.position(cell)];
        for _ in 0..streets.grid.cells() {
            let next = streets.next(cell, MARKET, 1);
            if next == cell {
                break;
            }
            cell = next;
            freight.push(streets.grid.position(cell));
        }
        assert_eq!(
            freight.last(),
            Some(&streets.destination(MARKET)),
            "broken quay walk on {seed}"
        );
        let metres: f32 = freight.windows(2).map(|pair| pair[0].dist(pair[1])).sum();
        let map = Layout {
            seed,
            blocks: port::buildings(seed),
            ..Layout::default()
        };
        Self {
            map,
            streets,
            freight,
            haul_m: metres.round() as u16,
            frontage: OnceCell::new(),
        }
    }

    pub fn frontage(&self) -> &Frontage {
        self.frontage.get_or_init(|| Frontage::survey(self))
    }

    /// The check uses the authority's lower, hand-height ray. Keep the
    /// feet within reach even allowing for the height of the cargo grip.
    pub fn reachable(&self, counter: &Counter) -> bool {
        let Counter { point, stand, hull } = *counter;
        let seed = self.map.seed;
        let customer = port::floor(seed, stand);
        let seller = hull.map_or_else(|| port::floor(seed, point), |boat| boat.top);
        self.streets.clear(stand)
            && point
                .dist(stand)
                .hypot(customer + 0.8 - seller - harbor::HALF_HEIGHT)
                < harbor::REACH
            && self.map.clear_at(stand, point, 0., 0.70)
            && (hull.is_some()
                || ((seller - customer).abs() < 0.25
                    && (0..=6).all(|i| {
                        self.streets
                            .clear(point + (stand - point) * (i as f32 / 6.))
                    })))
    }

    /// A shop faces out from the market footprint. Leave the public goods
    /// drop clear. A rover carries a pack to the verge along the freight
    /// walk, away from the pier, bridge and home thresholds.
    pub fn land(&self, channel: Channel) -> Counter {
        let seed = self.map.seed;
        let market = self.streets.destination(MARKET);
        let out = (market - inlet::site(seed).market).unit();
        let shop = channel == Channel::Shop;
        let bridge = town::bridge(seed);
        let pier = harbor::pier(seed);
        let mut best: Option<(f32, Counter)> = None;
        let mut consider = |stand: P, cost: f32| {
            if !self.streets.clear(stand)
                || pier.contains(stand, 0.4)
                || bridge.contains(stand, 0.4)
            {
                return;
            }
            for (x, z) in lanes::DIRECTIONS {
                let step = p(x as f32, z as f32);
                let point = stand - step * if x == 0 || z == 0 { 1.5 } else { 1. };
                if point.dist(market) < 0.95
                    || !self.streets.clear(point)
                    || pier.contains(point, 0.4)
                    || bridge.contains(point, 0.4)
                    || (lanes::HOMES..lanes::GOALS)
                        .any(|home| point.dist(self.streets.destination(home)) < 1.)
                {
                    continue;
                }
                let score = if shop {
                    point.dist(market) + 2. * (1. - step.unit().dot(out))
                } else {
                    let verge = self
                        .freight
                        .iter()
                        .map(|q| point.dist(*q))
                        .fold(f32::INFINITY, f32::min);
                    if verge < 0.9 {
                        continue;
                    }
                    cost + 1.5 - verge
                };
                if best.as_ref().is_some_and(|(prior, _)| *prior <= score) {
                    continue;
                }
                let counter = Counter {
                    point,
                    stand,
                    hull: None,
                };
                let table = wire::commerce::Counter::at(channel, point, stand).unwrap();
                if self.reachable(&counter) && self.frontage().fits(self, table, point, stand) {
                    best = Some((score, counter));
                }
            }
        };
        if shop {
            for z in -12..=12 {
                for x in -12..=12 {
                    consider(market + p(x as f32, z as f32) * lanes::STEP, 0.);
                }
            }
        } else {
            let mut metres = 0.;
            for path in self.freight.windows(2) {
                metres += path[0].dist(path[1]);
                let cost = (metres - f32::from(self.haul_m) * 0.5).abs();
                consider(path[1], cost);
                // A loaded party can turn on the freight walk. Set down
                // the pack beside the nearest clear verge, off that sweep.
                for n in 1..=6 {
                    for (dx, dz) in lanes::DIRECTIONS {
                        let offset = p(dx as f32, dz as f32) * (n as f32 * lanes::STEP);
                        consider(path[1] + offset, cost + 2. * offset.len());
                    }
                }
            }
        }
        best.unwrap_or_else(|| panic!("no accessible {channel:?} service on island {seed}"))
            .1
    }

    pub fn boat(&self) -> Option<Counter> {
        let seed = self.map.seed;
        let pier = harbor::pier(seed);
        let mut best = None;
        let mut clearance = MIN_DEPTH;
        // Middle three spaces between the 2.8 m pile intervals in
        // client/generators/harbor/coast.rs, snapped to the depth grid.
        for side in [-1., 1.] {
            for bay in [0., -2.75, 2.75] {
                let at = pier.center + p(0., bay);
                let hull = Berth {
                    center: at + p(side * 3.125, 0.),
                    half: p(0.875, 2.25),
                    top: harbor::SEA + 0.54,
                    yaw: 0.,
                };
                let counter = Counter {
                    point: hull.center - p(side * 0.50, 0.),
                    stand: at + p(side * 1., 0.),
                    hull: Some(hull),
                };
                let depth = approach_depth(seed, hull);
                if depth >= clearance && self.reachable(&counter) {
                    clearance = depth;
                    best = Some(counter);
                }
            }
        }
        best
    }
}

/// Draft 0.37 m with 0.13 m under the keel. Check the complete swept
/// rectangle outward past the crew boat's stern at its final berth.
pub(super) const MIN_DEPTH: f32 = 0.50;
pub(super) fn approach_depth(seed: u64, hull: Berth) -> f32 {
    let end = harbor::berth(seed) - p(0., harbor::HALF.z);
    let width = (8. * hull.half.x).ceil() as i32;
    let rows = (4. * (hull.center.z + hull.half.z - end.z)).ceil() as i32;
    let mut depth = f32::INFINITY;
    for row in 0..=rows {
        for col in 0..=width {
            let q = hull.center
                + p(
                    col as f32 * 0.25 - hull.half.x,
                    hull.half.z - row as f32 * 0.25,
                );
            if (q.x - end.x).abs() <= harbor::HALF.x + 0.15 {
                return 0.;
            }
            depth = depth.min(region::sea_depth(seed, q));
        }
    }
    depth
}
