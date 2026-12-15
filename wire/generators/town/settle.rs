//! Household demand sets the size of a settlement. Each claimant competes
//! for dry frontage near its work. An accepted path becomes a public right
//! of way before the next plot is considered.
use super::*;

fn draw(seed: u64, tag: u64) -> f32 {
    (stream(seed, tag) >> 40) as f32 / 16_777_216.
}

fn mill() -> Lot {
    // The wall against the wheel is the bearing. The race fixes its depth
    // and the grist door opens east onto the crossing approach.
    let half = p(2.65, 3.5);
    let center = p(
        WHEEL.x - 0.65,
        MILL_RACE.center.z + MILL_RACE.half.z + half.z,
    );
    Lot {
        block: Block {
            center,
            half,
            top: 5.2,
        },
        door: center + p(half.x + 1., 0.),
    }
}

#[derive(Clone, Copy)]
struct Claim {
    lot: Lot,
    earthwork: f32,
    key: u64,
}

fn propose(land: &Land, key: u64, inn: bool) -> Option<Claim> {
    // Guests arriving with the catch need an entrance on the lower
    // cartway. Survey that strip densely before allocating garden ground.
    let door = if inn {
        let z = START.z + (MARKET.z - START.z) * draw(key, 1);
        point(node(p(lane(z + COUNTRY) + 11. * draw(key, 11) - 5.5, z)))
    } else {
        point((stream(key, 1) % CELLS as u64) as usize)
    };
    let front = DIRECTIONS[(stream(key, 2) % 4) as usize];
    let (width, depth) = if inn {
        (3.08 + 0.56 * draw(key, 3), 2.4 + 0.44 * draw(key, 4))
    } else {
        // Narrow frontages can share a short drying court. Keep both
        // the door surround and the side bays inside the fitted shell.
        let depth = draw(key, 4);
        (
            1.65 + 1.07 * draw(key, 3).powi(2),
            1.73 + 0.64 * depth * depth,
        )
    };
    let center = door - front * (depth + 1.);
    let half = if front.x == 0. {
        p(width, depth)
    } else {
        p(depth, width)
    };
    let mut block = rect(center, half);
    if center.x.abs() + half.x > BANK - 1.15
        || center.z - half.z < LANDING.z + 0.75
        || center.z + half.z > region::MILL_END - 1.
        || door.x.abs() > BANK - 1.
        || door.z > region::MILL_END - 1.
        || door.z < LANDING.z
        || overlaps(block, rect(p(-0.4, WELL.z), p(5.35, 3.16)), 0.)
        || civic().iter().any(|&b| overlaps(block, b, 1.12))
    {
        return None;
    }
    // Allow two porters to pass, even on a bend. The court and bridge
    // are kept open by their actual footprints, independently of the road.
    let lo = (center.z - half.z - region::MILL_START) / SPACING;
    let hi = (center.z + half.z - region::MILL_START) / SPACING;
    if (lo.floor() as usize..=hi.ceil() as usize)
        .any(|r| (lane(point(r * WIDTH).z + COUNTRY) - center.x).abs() < half.x + 2.12)
    {
        return None;
    }
    if inn
        && (door.dist(START) > 16.
            || door.dist(STALL) > 16.
            || (door.x - lane(door.z + COUNTRY)).abs() > 5.5)
    {
        return None;
    }
    let foundation = land.level(center);
    let doorstep = land.level(door - front);
    let step = (land.height[node(door)] - doorstep).abs();
    if step > 0.23 || (foundation - land.height[node(door)]).abs() > 0.50 {
        return None;
    }
    let mut low = foundation;
    let mut high = foundation;
    let mut wet = 0.;
    // Round outwards for a conservative check between sampled corners.
    for i in patch(center, half + p(0.25, 0.25)) {
        let h = land.height[i];
        if h < harbor::SEA + 0.55 || land.slope[i] > 0.57 {
            return None;
        }
        low = low.min(h);
        high = high.max(h);
        wet += land.runoff[i];
    }
    let relief = high - low;
    if relief > if inn { 2.1 } else { 1.72 } {
        return None;
    }
    // Restricted floor space and a low, salt-exposed site both favour
    // storing gear above the working floor.
    let compact = ((18. - 4. * width * depth) / 6.).clamp(0., 1.);
    let spray = (1. - (foundation - harbor::DECK) / 3.).clamp(0., 1.);
    let loft = inn || draw(key, 5) < 0.20 + 0.50 * compact + 0.30 * spray;
    let wall = if inn {
        5.05
    } else if loft {
        4.09
    } else {
        3.05
    };
    block.top = foundation + wall + 0.66 * draw(key, 6);
    let lot = Lot { block, door };
    let yard = lot.yard();
    if patch(door, yard.half).any(|i| !land.open[i] || land.slope[i] > 0.32) {
        return None;
    }
    let drainage = wet * SPACING * SPACING / (4. * half.x * half.z);
    let earthwork = relief + 2. * step + 1.35 * drainage;
    Some(Claim {
        lot,
        earthwork,
        key,
    })
}

fn clear(claim: Claim, streets: &Streets, lots: &[Lot]) -> bool {
    let b = claim.lot.block;
    !lots.iter().any(|&other| {
        overlaps(b, other.block, 1.14)
            || claim.lot.door.dist(other.door) < 1.
            || overlaps(b, other.yard(), 0.38)
            || overlaps(claim.lot.yard(), other.block, 0.38)
    }) && patch(b.center, b.half + p(PAD + SPACING, PAD + SPACING)).all(|i| streets.traffic[i] == 0)
}

#[derive(Clone, Copy)]
struct Need {
    work: P,
    trips: u16,
    homes: u16,
}

impl Need {
    fn fishing(self, land: &Land) -> bool {
        self.work == LANDING || self.work == land.beach
    }
}

struct Settlement<'a> {
    land: &'a Land,
    lots: Vec<Lot>,
    streets: Streets,
}

impl Settlement<'_> {
    // Fit a working strip along the first frontage, one metre beyond
    // the standing point. The path's protected margin keeps the full
    // two-metre width clear of future walls.
    fn apron(&self, lot: Lot, span: i32) -> Option<(P, P)> {
        let at = point(node(lot.door + (lot.door - lot.block.center).unit()));
        let front = at - lot.door;
        let along = p(front.z, -front.x) * SPACING;
        let end = along * span as f32;
        let half = p(end.x.abs() + 1., end.z.abs() + 1.);
        if at.x.abs() + half.x > BANK
            || at.z - half.z < LANDING.z
            || at.z + half.z > region::MILL_END
            || patch(at, half).any(|i| {
                !self.streets.open[i] || self.land.slope[i] > 0.32 || self.streets.traffic[i] > 0
            })
        {
            return None;
        }
        Some((at, along))
    }

    // Different ground is on offer to each generation. The first crew
    // to settle a bench establishes a common and an actual haul route.
    fn found(&mut self, claims: &[Claim], need: Need, key: u64, haul: &[f32]) -> (P, Vec<usize>) {
        // A handcart needs a short traverse. Allow an extra metre of
        // working length per boat for nets and gear.
        let boats = if need.fishing(self.land) {
            need.homes / 2
        } else {
            0
        };
        let span = 2 + i32::from(boats);
        let mut offers: Vec<_> = claims
            .iter()
            .filter_map(|c| {
                let (at, along) = self.apron(c.lot, span)?;
                let i = node(at);
                // Passers-by favour shops. Growers value damp soil.
                // Gear and grain are cheaper to keep on draining ground.
                let site = if need.work == STALL {
                    3. * self.streets.frontage[i]
                } else if need.work == WELL_SIDE {
                    -18. * self.land.runoff[i]
                } else {
                    7. * self.land.runoff[i]
                };
                let cost = haul[i] + site + 2. * c.earthwork;
                Some((stream(key, c.key), cost, at, along, c.lot))
            })
            .collect();
        offers.sort_unstable_by_key(|o| o.0);
        offers.truncate(if boats > 0 { 4 * usize::from(boats) } else { 6 });
        offers.sort_by(|a, b| a.1.total_cmp(&b.1));
        for (_, _, at, along, lot) in offers {
            if let Some(path) = self.streets.walk(self.land, at, need.work, Some(lot.block)) {
                let traverse: Vec<_> = (-span..=span)
                    .map(|j| node(at + along * j as f32))
                    .collect();
                self.streets.occupy(lot.block);
                self.streets.use_path(&path, need.trips);
                self.streets.use_path(&traverse, need.trips);
                self.streets.connect(self.land, lot.door, at, need.trips);
                self.lots.push(lot);
                return (at, path);
            }
        }
        // No spare bench. Use the existing public workplace.
        (need.work, vec![])
    }

    fn site(
        &mut self,
        claims: &mut Vec<Claim>,
        work: P,
        trips: u16,
        price: impl Fn(&Claim, &Self) -> f32,
    ) -> bool {
        claims.retain(|&c| clear(c, &self.streets, &self.lots));
        while let Some((index, _)) = claims
            .iter()
            .enumerate()
            .map(|(i, c)| (i, price(c, self)))
            .min_by(|a, b| a.1.total_cmp(&b.1))
        {
            let lot = claims.swap_remove(index).lot;
            // Repeat the walk with this household's walls in place.
            if let Some(path) = self
                .streets
                .walk(self.land, lot.door, work, Some(lot.block))
            {
                self.streets.occupy(lot.block);
                self.streets.use_path(&path, trips);
                self.lots.push(lot);
                return true;
            }
        }
        false
    }

    fn neighbourhood(&mut self, claims: &mut Vec<Claim>, need: Need, group: u64) {
        claims.retain(|&c| clear(c, &self.streets, &self.lots));
        if claims.is_empty() {
            return;
        }
        let first = self.lots.len();
        // Survey once at the date of the claim. The final walk still
        // checks all later walls and prices the paths in use by then.
        let haul = self.streets.effort(self.land, need.work);
        let (court, route) = self.found(claims, need, group, &haul);
        let effort = self.streets.effort(self.land, court);
        let frontage = if need.work == STALL { 0.6 } else { 0.07 };
        let carry = if need.fishing(self.land) { 0.24 } else { 0.05 };
        for j in self.lots.len() - first..usize::from(need.homes) {
            let family = stream(group, j as u64);
            let price = |c: &Claim, town: &Self| {
                let at = c.lot.door;
                let i = node(at);
                let front = (at - c.lot.block.center).unit();
                // Face the common or an earlier household on this terrace.
                let share = |q: P| {
                    let rise = (town.land.height[i] - town.land.height[node(q)]).abs();
                    let turn = 1. - front.dot((q - at).unit());
                    at.dist(q) + 3. * rise + 3. * turn
                };
                let local = town.lots[first..]
                    .iter()
                    .map(|l| share(l.door))
                    .fold(share(court), f32::min);
                0.14 * effort[i]
                    + carry * haul[i]
                    + 0.68 * local
                    + frontage * town.streets.frontage[i]
                    + 0.52 * c.earthwork
                    + 3.2 * draw(family, c.key)
            };
            if !self.site(claims, court, need.trips, price) {
                break;
            }
            self.streets.use_path(&route, need.trips);
        }
    }
}

pub(super) fn grow(land: &Land, seed: u64) -> Plan {
    let fleet = 4 + stream(seed, 321) as u16 % 4;
    let skiffs = 1 + stream(seed, 322) as u16 % (fleet - 1);
    with_fleet(land, seed, fleet, skiffs)
}

pub(super) fn with_fleet(land: &Land, seed: u64, fleet: u16, skiffs: u16) -> Plan {
    assert!(skiffs > 0 && skiffs < fleet);
    let mut town = Settlement {
        land,
        lots: vec![mill()],
        streets: Streets::new(land),
    };
    town.streets
        .public(land, town.lots[terrain::MILL], fleet, skiffs);
    let pool = |tag, count, inn| {
        (0..count)
            .filter_map(|i| propose(land, stream(stream(seed, tag), i), inn))
            .collect::<Vec<_>>()
    };

    // Visiting crews on deeper boats favour lodgings near the quay.
    // A large inshore fleet shifts custom uphill towards the market.
    let board = (fleet - skiffs) as f32 / fleet as f32;
    let inn_cost = |c: &Claim, town: &Settlement| {
        let at = c.lot.door;
        0.60 * (at.dist(START) * board + at.dist(STALL) * (1. - board))
            + 0.87 * town.streets.frontage[node(at)]
            + 0.62 * c.earthwork
            + 3.6 * draw(stream(seed, 122), c.key)
    };
    assert!(
        town.site(&mut pool(121, 960, true), STALL, 12, inn_cost),
        "no inn on page {seed}"
    );
    town.streets
        .connect(land, town.lots[terrain::INN].door, START, 8);

    // Two households crew each boat. The larger landing trade has first
    // claim. Later growth order is independent of plot and family draws.
    let needs = [
        Need {
            work: LANDING,
            trips: 6,
            homes: 2 * (fleet - skiffs),
        },
        Need {
            work: land.beach,
            trips: 4,
            homes: 2 * skiffs,
        },
        Need {
            work: STALL,
            trips: 7,
            homes: 2 + fleet / 2,
        },
        Need {
            work: INTAKE,
            trips: 5,
            homes: 3 + (stream(seed, 323) % 3) as u16,
        },
        Need {
            work: WELL_SIDE,
            trips: 3,
            homes: 5 + (stream(seed, 324) % 3) as u16,
        },
    ];
    let mut order: Vec<_> = (0..needs.len()).collect();
    let earliest = if 2 * skiffs > fleet {
        land.beach
    } else {
        LANDING
    };
    order.sort_by_key(|&i| {
        (
            needs[i].work != earliest,
            stream(stream(seed, 325), i as u64),
        )
    });
    let mut claims = pool(243, 32_768, false);
    for i in order {
        town.neighbourhood(&mut claims, needs[i], stream(seed, 500 + i as u64));
    }
    // Household water runs and market days add foot traffic and shortcuts
    // across the surviving open land after growth has stopped.
    for (index, lot) in town.lots.iter().enumerate() {
        let destination = if stream(seed, 821 + index as u64).is_multiple_of(3) {
            STALL
        } else {
            WELL_SIDE
        };
        town.streets.connect(land, lot.door, destination, 2);
    }
    let wear = town.streets.wear(land, &town.lots);
    Plan {
        lots: town.lots,
        wear,
    }
}
