//! Competing claims on finite land. Costs use the existing public walks,
//! then the winning household must still get to work with its own walls up.
use super::*;

use economy::{COHORTS, Economy, Venture};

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
    supplier: &'a Work,
    family: u64,
}

#[derive(Clone, Copy)]
struct Claim {
    block: Block,
    door: P,
    node: usize,
    earthwork: f32,
    fertility: f32,
    neighbours: f32,
    access: f32,
    key: u64,
}

impl Claim {
    // A delivery starts in front of the door. A high-traffic lane on
    // the other side of the building is less useful than an open approach.
    // Price the final metre of turning a load separately from the trip.
    fn apron(self, land: &Land) -> usize {
        let normal = (self.door - self.block.center).unit();
        land.node(self.door + normal)
    }

    fn yard(self) -> Block {
        rect(self.door, square(0.80))
    }

    // Revalue each surviving claim when a neighbour builds. Front doors
    // facing a common court can share paving, while unloading against a
    // blank wall needs a detour. A crowded bench commands a higher rent.
    fn adjacent(&mut self, lot: Lot) -> bool {
        if !clear(*self, lot) {
            return false;
        }
        let d = self.block.center.dist(lot.block.center);
        if d < 14. {
            self.neighbours += (14. - d) / 8.;
            let face = (self.door - self.block.center).unit();
            let other = (lot.door - lot.block.center).unit();
            let path = lot.door - self.door;
            if path.dot(face) > 0.5 && path.dot(other) < -0.5 && path.len() < 5. {
                // A shared unloading court saves a second access lane.
                // Charge the best shared connection only once.
                self.access = self.access.min((path.len() - 5.) * 1.28);
            } else if lot.block.contains(self.door + face * 2.2, 0.6) {
                self.access += 1.8;
            }
        }
        true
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
        neighbours: 0.,
        access: 0.,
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
    travel: Vec<Travel>,
    well: &'a Work,
    stall: &'a Work,
    landing: &'a Work,
    shore: &'a Work,
    inland: &'a Work,
    grind: &'a Work,
}

// The occupied route remains an easement. A new tenancy can choose a new
// path. People who stay keep their known way even as public trade reroutes.
struct Travel {
    work: Vec<usize>,
    supply: Vec<usize>,
    water: Vec<usize>,
}

impl Town<'_> {
    fn move_in(
        &mut self,
        address: usize,
        work: Vec<usize>,
        supplier: &Work,
    ) -> Result<(), &'static str> {
        let door = self.lots[address].door;
        let walk = |goal| self.streets.walk(self.land, door, goal, None, false);
        let water = walk(self.well.at).ok_or("household cut off from well")?;
        let supply = walk(supplier.at).ok_or("household cut off from supplier")?;
        for path in [&work, &water, &supply] {
            self.streets.use_path(self.land, path, 1, false);
        }
        let travel = Travel {
            work,
            water,
            supply,
        };
        if address == self.travel.len() {
            self.travel.push(travel);
        } else {
            self.travel[address] = travel;
        }
        Ok(())
    }

    fn admit(&self, economy: &mut Economy, index: usize, offer: Venture, work: P) {
        let metres = self.travel[index]
            .work
            .windows(2)
            .map(|pair| self.land.point(pair[0]).dist(self.land.point(pair[1])))
            .sum::<f32>();
        if index == economy.history.households.len() {
            economy.clear(self.land, self.lots[index].block);
        }
        economy.admit(
            index,
            offer,
            work,
            metres.round() as u16,
            self.lots[index].capacity(),
        );
    }

    fn deliveries(&mut self, h: &mut [Household]) {
        for (home, walk) in h.iter_mut().zip(&self.travel) {
            if home.residents == 0 {
                continue;
            }
            let water = u16::from(home.residents).div_ceil(2);
            let orders = home.trips - water;
            self.streets.use_path(self.land, &walk.water, water, false);
            self.streets.use_path(self.land, &walk.work, orders, false);
            self.streets
                .use_path(self.land, &walk.supply, orders, false);
            home.trips += orders;
        }
    }

    // Take the most fertile accessible bed, discounted by the effort of
    // carrying water, flood exposure and breaking up a busy frontage.
    fn till(&mut self, claims: &mut Vec<Claim>) -> Option<Holding> {
        claims.retain(|c| self.streets.clear(self.land, c.block));
        let value = |c: &Claim| {
            12. * c.fertility + 0.14 * (4. * c.block.half.x * c.block.half.z)
                - 0.069 * self.well.metres(c.node)
                - 0.029 * self.stall.metres(c.node)
                - 1.3 * self.streets.frontage[c.node]
                - c.earthwork
        };
        loop {
            let (index, _) = claims
                .iter()
                .enumerate()
                .filter(|(_, c)| self.well.prices[c.node] != u32::MAX)
                .map(|(i, c)| (i, value(c)))
                .max_by(|a, b| a.1.total_cmp(&b.1))?;
            let c = claims.swap_remove(index);
            let Some(path) =
                self.streets
                    .walk(self.land, c.door, self.well.at, Some(c.block), false)
            else {
                continue;
            };
            self.streets.occupy(self.land, c.block);
            self.streets.use_path(self.land, &path, 1, false);
            claims.retain(|other| {
                !overlaps(other.block, c.block, 0.75) && !overlaps(other.yard(), c.block, 0.55)
            });
            return Some(Holding {
                tenant: self.lots.len(),
                center: c.block.center,
                half: c.block.half,
                gate: c.door,
                harvest: 0,
            });
        }
    }

    fn expand(
        &mut self,
        economy: &mut Economy,
        claims: &mut Vec<Claim>,
    ) -> Result<(), &'static str> {
        while let Some(offer) = economy.next() {
            if self.lots.len() == MAX && economy.vacant().next().is_none() {
                break;
            }
            let bed;
            let mut field = None;
            let (sea, grain) = economy.shipments();
            let from_inland = draw(offer.key, 42) * f32::from(sea + grain) < f32::from(grain);
            let (work, supplier) = match offer.trade {
                Trade::Fish if draw(offer.key, 41) < 0.5 => (self.shore, self.landing),
                Trade::Fish => (self.landing, self.stall),
                Trade::Grain => (self.grind, self.inland),
                Trade::Market => (
                    self.stall,
                    if from_inland {
                        self.inland
                    } else {
                        self.landing
                    },
                ),
                Trade::Garden => {
                    let h = &economy.history;
                    let old = h
                        .holdings
                        .iter()
                        .position(|field| !field.tended(&h.households));
                    let index = if let Some(index) = old {
                        index
                    } else {
                        let parcel = self.till(claims).ok_or("no viable crop land")?;
                        economy.clear(self.land, rect(parcel.center, parcel.half));
                        economy.history.holdings.push(parcel);
                        economy.history.holdings.len() - 1
                    };
                    field = Some(index);
                    bed = Work::new(
                        self.land,
                        &self.streets,
                        economy.history.holdings[index].gate,
                    );
                    (&bed, self.stall)
                }
                Trade::Mill | Trade::Inn => unreachable!(),
            };
            // An empty roof is cheaper to repair than a new one is to raise.
            // Compare both legs of the haul and reusing a fitted workshop.
            let reuse = economy.vacant().min_by_key(|&index| {
                let lot = self.lots[index];
                let i = self.land.node(lot.door);
                let conversion = if lot.trade == offer.trade { 0 } else { 1200 };
                work.prices[i]
                    .saturating_add(supplier.prices[i])
                    .saturating_add(conversion)
            });
            if let Some(j) = field {
                economy.history.holdings[j].tenant = reuse.unwrap_or(self.lots.len());
            }
            if let Some(index) = reuse {
                let walk = self
                    .streets
                    .walk(self.land, self.lots[index].door, work.at, None, false)
                    .ok_or("unreachable workplace")?;
                self.move_in(index, walk, supplier)?;
                self.admit(economy, index, offer, work.at);
            } else {
                let need = Demand {
                    trade: offer.trade,
                    family: offer.key,
                    work,
                    supplier,
                };
                self.claim(claims, need)?;
                let index = self.lots.len() - 1;
                self.admit(economy, index, offer, work.at);
                claims.retain_mut(|c| c.adjacent(self.lots[index]));
            }
        }
        Ok(())
    }

    fn claim(&mut self, claims: &mut Vec<Claim>, need: Demand<'_>) -> Result<(), &'static str> {
        claims.retain(|c| self.streets.clear(self.land, c.block));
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
                _ => 0.,
            };
            // Some merchants and grain factors receive raw goods from
            // inland. They price both walks and the longer loaded leg.
            let apron = c.apron(self.land);
            let work = need.work.metres(i);
            let supply = need.supplier.metres(i);
            // If a handcart must turn all the way around, the load is
            // carried from the side instead. Its detour is at most the
            // distance around the half-frontage and the return to the door.
            let around = 2. * c.block.half.x.max(c.block.half.z);
            let delivery = (1. + need.supplier.metres(apron) - supply).clamp(0., around);
            let footfall = self.streets.frontage[i];
            let outside = self.streets.frontage[apron];
            let travel = 0.32 * (work + supply) + 0.36 * work.max(supply);
            0.152 * travel
                + 0.027 * self.well.metres(i)
                + 0.023 * self.stall.metres(i)
                + goods
                + space_cost
                + 0.44 * c.neighbours
                + c.access
                + 0.99 * c.earthwork
                + 0.32 * delivery
                - shopfront * (footfall * 0.5 + outside * 0.5)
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
            let loft = draw(c.key, 5) < 0.09 + 0.16 * c.neighbours + 0.025 * (space - 14.);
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
            self.lots.push(Lot {
                block,
                door: c.door,
                trade: need.trade,
            });
            return self.move_in(self.lots.len() - 1, path, need.supplier);
        }
        Err(if need.trade == Trade::Inn {
            "no suitable inn"
        } else {
            "no accessible household plot"
        })
    }
}

pub(super) fn stands(land: &Land, cost: &[u32], object: Block, towards: P) -> Option<P> {
    let price = |q: P| q.dist(towards) + land.grade[land.node(q)] * 5.;
    DIRECTIONS
        .into_iter()
        .map(|direction| {
            let reach = direction.dot(object.half).abs() + 1.10;
            land.point(land.node(object.center + direction * reach))
        })
        .filter(|&at| cost[land.node(at)] != u32::MAX)
        .min_by(|&a, &b| price(a).total_cmp(&price(b)))
        .or_else(|| {
            // If mid-face access is obstructed, a worker can step along
            // the same counter or well rim. Keep the entire reach normal
            // to a face and within the original snapped stand-off range.
            land.patch(object.center, object.half + square(1.31))
                .filter(|&i| cost[i] != u32::MAX)
                .map(|i| land.point(i))
                .filter(|&q| {
                    let d = q - object.center;
                    let x = d.x.abs() - object.half.x;
                    let z = d.z.abs() - object.half.z;
                    x.min(z) <= 0. && (0.79..=1.31).contains(&x.max(z))
                })
                .min_by(|&a, &b| price(a).total_cmp(&price(b)))
        })
}

// Test the occupied street network before committing the first tenancy.
// The hydraulic site, water, civic structures and clearance rules stay fixed.
fn founding(land: &Land) -> Result<(Streets, Vec<u32>, P, P), &'static str> {
    let site = land.site;
    // The two cuts can meet. A convenient route still needs a level
    // timber joint at both bearings after the pier and plinths are set.
    let span = land.deck.half.x.max(land.deck.half.z);
    let across = site.across;
    let side = p(-across.z, across.x);
    for sign in [-1., 1.] {
        for offset in -5..=5 {
            let q = site.bridge + across * (span * sign) + side * (offset as f32 * 0.25);
            if (land.level(q) - land.deck.top).abs() >= 0.001 {
                return Err("uneven bridge bearing");
            }
        }
    }
    let streets = Streets::new(land);
    let access = streets.prices(land, site.landing);
    if access[land.node(mill(site).door)] == u32::MAX {
        return Err("inaccessible mill");
    }
    let public = civic(site, land.deck);
    let stall = stands(land, &access, public[1], site.well).ok_or("inaccessible market")?;
    let well = stands(land, &access, public[0], stall).ok_or("inaccessible well")?;
    streets
        .walk(land, site.landing, site.exit, None, true)
        .ok_or("no loaded walk inland")?;
    Ok((streets, access, stall, well))
}

#[test]
fn a_blocked_mill_rejects_the_proposal_without_moving_the_door() {
    let seed = wire::worlds::id(0);
    let site = inlet::site(seed);
    let mut land = Land::survey(seed, site);
    let door = land.node(mill(site).door);
    let (_, _, stall, well) = founding(&land).expect("connected control");
    land.open[door] = false;
    assert!(matches!(founding(&land), Err("inaccessible mill")));
    assert_eq!(land.site, site);
    land.open[door] = true;
    let (_, _, restored_stall, restored_well) = founding(&land).expect("reopened mill");
    assert_eq!((stall, well), (restored_stall, restored_well));
}

pub(super) fn grow(seed: u64, history: u64, price: u16) -> Plan {
    try_grow(seed, history, price).unwrap_or_else(|reason| panic!("island {seed}, {reason}"))
}

pub(super) fn try_grow(seed: u64, history: u64, price: u16) -> Result<Plan, &'static str> {
    let site = inlet::site(seed);
    let mut land = Land::try_survey(seed, site).ok_or("no dry bank bearings")?;
    let (mut streets, access, stall, well) = founding(&land)?;
    let mut economy = Economy::new(&land, seed, history, price);
    economy.begin();
    if !economy.can_found() {
        return Err("insufficient local timber for the mill and inn");
    }
    let (orders, grist) = economy.shipments();
    let mill = mill(site);
    let civic = civic(site, land.deck);

    // The largest consignments break ground first. A grain-heavy arrival
    // can send subsequent buyers down the mill track. A busy landing can
    // do the opposite. Only trips reaching both banks earn bridge traffic.
    let mut founders = [
        (site.landing, stall, orders.div_ceil(3)),
        (site.exit, mill.door, grist.div_ceil(2)),
        (site.landing, mill.door, grist.div_ceil(4)),
        (mill.door, stall, grist.div_ceil(3)),
        (stall, well, (orders + grist).div_ceil(8)),
    ];
    founders.sort_by_key(|&(_, _, trips)| std::cmp::Reverse(trips));
    for (a, b, trips) in founders {
        streets.connect(&land, a, b, trips);
    }
    let mut route = streets.freight(&land, (orders + grist).div_ceil(4));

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
            .map(|(_, index)| index)
            .ok_or("no accessible shore")
    };
    let shore = land.point(best(&|i, q| {
        let d = q.dist(site.landing);
        3. * (land.height[i] - harbor::SEA - 0.54).abs()
            + 0.16 * (d - 9.).abs()
            + land.grade[i]
            + 0.03 * access[i] as f32 * (SPACING / 100.)
    })?);
    streets.connect(&land, shore, site.landing, orders.div_ceil(8));
    if land.margin(site.beacon) > 3.5 {
        let light = land.point(best(&|_, q| q.dist(site.beacon))?);
        if light.dist(site.beacon) < 4.5 {
            streets.connect(&land, light, site.landing, orders.div_ceil(12));
        }
    }

    // Leave room to unload, pass a returning cart, draw water, and reach
    // both ends of the bridge. The north strip hands over to the island tracks.
    let mut reserves = vec![
        rect(site.landing, p(3.20, 3.)),
        rect(site.exit + p(0., 2.), p(1.80, 4.)),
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
    let inland = Work::new(&land, &streets, site.exit);
    let stall = Work::new(&land, &streets, stall);
    let well = Work::new(&land, &streets, well);
    let grind = Work::new(&land, &streets, mill.door);
    let shore = Work::new(&land, &streets, shore);
    let mut town = Town {
        land: &land,
        lots: vec![mill],
        travel: Vec::new(),
        streets,
        well: &well,
        stall: &stall,
        landing: &landing,
        shore: &shore,
        inland: &inland,
        grind: &grind,
    };
    let operator = Venture {
        trade: Trade::Mill,
        key: stream(history, 120),
    };
    let keeper = Venture {
        trade: Trade::Inn,
        key: stream(history, 122),
    };
    let walk = town
        .streets
        .walk(&land, mill.door, stall.at, None, false)
        .ok_or("mill has no route to market")?;
    town.move_in(terrain::MILL, walk, &inland)?;
    town.admit(&mut economy, terrain::MILL, operator, stall.at);
    town.claim(
        &mut inns,
        Demand {
            trade: keeper.trade,
            work: &stall,
            supplier: &landing,
            family: keeper.key,
        },
    )?;
    town.admit(&mut economy, terrain::INN, keeper, stall.at);
    claims.retain_mut(|c| c.adjacent(town.lots[terrain::INN]));

    let mut early = None;
    let mut last_crossings = 0;
    for generation in 1..=COHORTS {
        if generation > 1 {
            town.streets.age();
            economy.begin();
        }
        town.expand(&mut economy, &mut claims)?;
        economy.produce(&land);
        town.deliveries(&mut economy.history.households);
        let g = economy.now;
        for (a, b, sacks) in [
            (site.landing, stall.at, g.catch + g.imports + g.exports),
            (site.exit, mill.door, g.grain),
            (mill.door, stall.at, g.flour),
            (stall.at, well.at, g.population),
        ] {
            town.streets.connect(&land, a, b, sacks.div_ceil(4));
        }
        let cargo = (g.grain + g.exports + g.imports).div_ceil(4);
        if cargo > 0 {
            route = town.streets.freight(&land, cargo);
        }
        economy.finish(town.streets.crossings - last_crossings);
        last_crossings = town.streets.crossings;
        if generation == 1 {
            early = Some(study::Snapshot::take(
                &land,
                &town.streets,
                &town.lots,
                &economy.history,
            ));
        }
    }
    let Town {
        streets,
        mut lots,
        travel,
        ..
    } = town;
    let wear = streets.wear(&land);
    land.finish(&mut lots, &wear);
    for (i, walk) in travel.iter().enumerate() {
        for path in [&walk.work, &walk.water, &walk.supply] {
            for &j in path {
                if !land.open[j] || wear[j] < 64 {
                    eprintln!(
                        "page {seed}, lot {i} lost a trip at {:?}, grade {:.3} wear {}",
                        land.point(j),
                        land.grade[j],
                        wear[j]
                    );
                    return Err("household trip blocked after earthworks");
                }
            }
        }
    }
    Ok(Plan {
        land,
        lots,
        wear,
        stall: stall.at,
        well: well.at,
        route,
        crossings: streets.crossings,
        history: economy.history,
        early: early.unwrap(),
    })
}
