//! Competing claims on finite land. Costs use the existing public walks,
//! then the winning household must still get to work with its own walls up.
use super::*;

fn draw(seed: u64, tag: u64) -> f32 {
    (stream(seed, tag) >> 40) as f32 / 16_777_216.
}

pub(super) fn boats(seed: u64) -> u16 {
    4 + (stream(seed, 321) % 5) as u16
}

struct Work {
    at: P,
    prices: Vec<u32>,
}

impl Work {
    fn new(land: &Land, streets: &Streets, at: P) -> Self {
        Self {
            at,
            prices: streets.prices(land, at),
        }
    }

    // One cardinal half-metre costs at least 100. Express bids in equivalent
    // metres on level ground, never crow-flight distance through a channel.
    fn metres(&self, i: usize) -> f32 {
        self.prices[i] as f32 * (SPACING / 100.)
    }
}

struct Demand<'a> {
    trade: Trade,
    work: &'a Work,
    trips: u16,
    family: u64,
}

#[derive(Clone, Copy)]
struct Claim {
    block: Block,
    door: P,
    node: usize,
    earthwork: f32,
    fertility: f32,
    key: u64,
}

impl Claim {
    fn yard(self) -> Block {
        rect(self.door, square(0.80))
    }
}

fn propose(land: &Land, key: u64, inn: bool, reserves: &[Block]) -> Option<Claim> {
    let i = (stream(key, 1) % CELLS as u64) as usize;
    if !land.open[i] || land.grade[i] > 0.31 {
        return None;
    }
    let door = land.point(i);
    let front = DIRECTIONS[(stream(key, 2) % 4) as usize];
    let (width, depth) = if inn {
        (3.0 + 0.63 * draw(key, 3), 2.4 + 0.44 * draw(key, 4))
    } else {
        let size = draw(key, 4);
        (1.83 + 0.92 * draw(key, 3), 1.73 + 0.73 * size * size)
    };
    let center = door - front * (depth + 1.);
    let half = if front.x == 0. {
        p(width, depth)
    } else {
        p(depth, width)
    };
    let block = rect(center, half);
    if land.margin(door) < 2.
        || land.margin(center - half) < 2.5
        || land.margin(center + half) < 2.5
        || reserves.iter().any(|&b| overlaps(block, b, 0.))
        || land
            .patch(door, square(0.80))
            .any(|j| !land.open[j] || land.grade[j] > 0.34 || land.deck.contains(land.point(j), 0.))
    {
        return None;
    }
    let sill = land.level(door - front);
    let step = (land.height[i] - sill).abs();
    if step > 0.20 || (land.level(center) - sill).abs() > 0.48 {
        return None;
    }
    let mut low = sill;
    let mut high = sill;
    let mut cost = 0.;
    let mut fertility = 0.;
    let mut samples = 0;
    // Conservative envelope around the whole foundation, including the
    // slope above and below it. Unstable, flood-prone land is left unbuilt.
    for j in land.patch(center, half + square(0.35)) {
        let h = land.height[j];
        let soil = &land.soil[j];
        if h < harbor::SEA + 0.55
            || land.river[j].is_some()
            || land.grade[j] > 0.52
            || soil.flood > 0.84
        {
            return None;
        }
        low = low.min(h);
        high = high.max(h);
        cost += 1.25 * land.runoff[j] + soil.flood * 2.6 + soil.moisture * 0.48 + soil.cover * 0.31;
        fertility += soil.fertility;
        samples += 1;
    }
    let relief = high - low;
    if relief > if inn { 2.12 } else { 1.68 } {
        return None;
    }
    // A narrow foundation following a contour disturbs less ground.
    let area = 4. * half.x * half.z;
    let earthwork = relief * (0.72 + area * 0.018) + 2. * step + cost / samples as f32;
    Some(Claim {
        block,
        door,
        node: i,
        earthwork,
        fertility: fertility / samples as f32,
        key,
    })
}

fn clear(c: Claim, lot: Lot) -> bool {
    !overlaps(c.block, lot.block, 1.18)
        && c.door.dist(lot.door) >= 1.15
        && !overlaps(c.block, lot.yard(), 0.48)
        && !overlaps(c.yard(), lot.block, 0.48)
}

// Water and market access matter to every family. Occupations additionally
// value different floor areas, soils and passing trade.
struct Town<'a> {
    land: &'a Land,
    streets: Streets,
    lots: Vec<Lot>,
    well: &'a Work,
    stall: &'a Work,
    landing: &'a Work,
}

impl Town<'_> {
    fn claim(&mut self, claims: &mut Vec<Claim>, need: Demand<'_>) -> bool {
        let last = *self.lots.last().unwrap();
        claims.retain(|&c| clear(c, last) && self.streets.clear(self.land, c.block));
        let (space, shopfront) = match need.trade {
            Trade::Inn => (34., 4.8),
            Trade::Fish => (16., 0.88),
            Trade::Market => (19., 3.15),
            Trade::Garden => (14., 0.36),
            Trade::Grain => (22., 1.55),
            Trade::Mill => unreachable!(),
        };
        let price = |c: &Claim| {
            let i = c.node;
            let space_cost = (4. * c.block.half.x * c.block.half.z - space).abs() * 0.10;
            let goods = match need.trade {
                Trade::Inn => 0.10 * self.landing.metres(i),
                Trade::Garden => 1.95 * (1. - c.fertility),
                Trade::Market => 0.043 * self.landing.metres(i),
                _ => 0.,
            };
            0.152 * need.work.metres(i)
                + 0.027 * self.well.metres(i)
                + 0.023 * self.stall.metres(i)
                + goods
                + space_cost
                + 0.99 * c.earthwork
                - shopfront * self.streets.frontage[i]
                + 1.6 * draw(need.family, c.key)
        };
        while let Some((index, _)) = claims
            .iter()
            .enumerate()
            .filter(|(_, c)| need.work.prices[c.node] != u32::MAX)
            .map(|(i, c)| (i, price(c)))
            .min_by(|a, b| a.1.total_cmp(&b.1))
        {
            let c = claims.swap_remove(index);
            let Some(path) =
                self.streets
                    .walk(self.land, c.door, need.work.at, Some(c.block), false)
            else {
                continue;
            };
            // Where nearby land has already filled, absorb demand in a loft.
            let neighbours = self
                .lots
                .iter()
                .filter(|b| b.block.center.dist(c.block.center) < 11.)
                .count();
            let loft = draw(c.key, 5) < 0.09 + 0.11 * neighbours as f32 + 0.025 * (space - 14.);
            let wall = if need.trade == Trade::Inn {
                5.05
            } else if loft {
                4.09
            } else {
                3.05
            };
            let block = Block {
                top: wall + 0.66 * draw(c.key, 6),
                ..c.block
            };
            self.streets.occupy(self.land, block);
            self.streets.use_path(self.land, &path, need.trips, false);
            let errand = match need.trade {
                Trade::Inn => self.landing.at,
                Trade::Garden | Trade::Market => self.well.at,
                _ => {
                    if draw(need.family, 77) < 0.5 {
                        self.stall.at
                    } else {
                        self.well.at
                    }
                }
            };
            self.streets.connect(
                self.land,
                c.door,
                errand,
                if need.trade == Trade::Inn { 8 } else { 2 },
            );
            self.lots.push(Lot {
                block,
                door: c.door,
                trade: need.trade,
            });
            return true;
        }
        false
    }
}

fn stands(land: &Land, cost: &[u32], object: Block, towards: P) -> P {
    DIRECTIONS
        .into_iter()
        .map(|direction| {
            let reach = direction.dot(object.half).abs() + 1.10;
            land.point(land.node(object.center + direction * reach))
        })
        .filter(|&at| cost[land.node(at)] != u32::MAX)
        .min_by(|&a, &b| {
            let price = |q: P| q.dist(towards) + land.grade[land.node(q)] * 5.;
            price(a).total_cmp(&price(b))
        })
        .expect("no accessible side of public site")
}

pub(super) fn grow(seed: u64, site: Site, fleet: u16) -> Plan {
    let mut land = Land::survey(seed, site);
    let mill = mill(site);
    let mut streets = Streets::new(&land);
    let access = streets.prices(&land, site.landing);
    let civic = civic(site, land.deck);
    let stall = stands(&land, &access, civic[1], site.well);
    let well = stands(&land, &access, civic[0], stall);

    // Let the first generation price journeys on the same unbroken ground.
    // Fish land at the quay, grain arrives by land and sea, flour goes to
    // market and every stall needs water. Only journeys that actually cross
    // the river support a bridge. Later generations inherit their paths.
    let founders = [
        (site.landing, stall, 4 * fleet),
        (site.exit, mill.door, 14),
        (site.landing, mill.door, fleet),
        (site.landing, site.exit, fleet),
        (mill.door, stall, 11),
        (stall, well, 17),
    ]
    .map(|(a, b, trips)| {
        let path = streets
            .walk(&land, a, b, None, false)
            .unwrap_or_else(|| panic!("page {seed}, unreachable {a:?} to {b:?}"));
        (path, trips)
    });
    for (path, trips) in founders {
        streets.use_path(&land, &path, trips, false);
    }
    let route = streets.freight(&land, 10 + 2 * fleet);

    let best = |score: &dyn Fn(usize, P) -> f32| {
        (0..CELLS)
            .filter(|&i| {
                access[i] != u32::MAX
                    && land.margin(land.point(i)) > 2.
                    && !land.deck.contains(land.point(i), 2.)
                    && land.grade[i] < 0.27
            })
            .map(|i| (score(i, land.point(i)), i))
            .min_by(|a, b| a.0.total_cmp(&b.0))
            .unwrap()
            .1
    };
    let garden = land.point(best(&|i, q| {
        let soil = &land.soil[i];
        q.dist(well) * 0.081
            + 3. * (1. - soil.fertility)
            + 2. * soil.flood
            + 2.2 * land.grade[i]
            + 2. * streets.frontage[i]
    }));
    let shore = land.point(best(&|i, q| {
        let d = q.dist(site.landing);
        3. * (land.height[i] - harbor::SEA - 0.54).abs() + 0.16 * (d - 9.).abs() + land.grade[i]
    }));
    streets.connect(&land, shore, site.landing, fleet);
    streets.connect(&land, garden, well, 5);
    if land.margin(site.beacon) > 3.5 {
        let light = land.point(best(&|_, q| q.dist(site.beacon)));
        if light.dist(site.beacon) < 4.5 {
            streets.connect(&land, light, site.landing, 4);
        }
    }

    // Leave room to unload, pass a returning cart, draw water, and reach
    // both ends of the bridge. The north strip hands over to the island tracks.
    let mut reserves = vec![
        rect(site.landing, p(3.20, 3.)),
        rect(site.exit + p(0., 2.), p(1.80, 4.)),
        rect(garden, square(1.50)),
        rect(shore, square(1.10)),
        rect(land.deck.center, land.deck.half + square(2.)),
    ];
    for b in civic {
        reserves.push(rect(b.center, b.half + square(1.80)));
    }
    let pool = |tag, count, inn| {
        (0..count)
            .filter_map(|i| propose(&land, stream(stream(seed, tag), i), inn, &reserves))
            .filter(|&c| clear(c, mill) && streets.clear(&land, c.block))
            .collect::<Vec<_>>()
    };
    let mut inns = pool(121, 6000, true);
    let mut claims = pool(243, 28000, false);

    let landing = Work::new(&land, &streets, site.landing);
    let stall = Work::new(&land, &streets, stall);
    let well = Work::new(&land, &streets, well);
    let grind = Work::new(&land, &streets, mill.door);
    let garden = Work::new(&land, &streets, garden);
    let shore = Work::new(&land, &streets, shore);
    let mut town = Town {
        land: &land,
        lots: vec![mill],
        streets,
        well: &well,
        stall: &stall,
        landing: &landing,
    };
    assert!(
        town.claim(
            &mut inns,
            Demand {
                trade: Trade::Inn,
                work: &stall,
                trips: 12,
                family: stream(seed, 122)
            }
        ),
        "no suitable inn on page {seed}"
    );

    // Family identities and arrival order survive a change in fleet size.
    let mut needs = Vec::new();
    let mut add = |trade, work, trips, tag| {
        needs.push(Demand {
            trade,
            work,
            trips,
            family: stream(seed, tag),
        })
    };
    for i in 0..u64::from(fleet) {
        add(Trade::Fish, &landing, 6, 500 + i);
        add(Trade::Fish, &shore, 4, 520 + i);
    }
    for i in 0..u64::from(2 + fleet / 2) {
        add(Trade::Market, &stall, 7, 540 + i);
    }
    for i in 0..4 + stream(seed, 323) % 3 {
        add(Trade::Grain, &grind, 5, 560 + i);
    }
    for i in 0..5 + stream(seed, 324) % 3 {
        add(Trade::Garden, &garden, 3, 580 + i);
    }
    needs.sort_by_key(|d| stream(d.family, 325));
    for need in needs {
        if !town.claim(&mut claims, need) {
            break;
        }
    }
    let Town {
        streets, mut lots, ..
    } = town;
    let wear = streets.wear(&land);
    land.finish(&mut lots, &wear);
    Plan {
        land,
        lots,
        wear,
        stall: stall.at,
        well: well.at,
        route,
        crossings: streets.crossings,
        fleet,
    }
}
