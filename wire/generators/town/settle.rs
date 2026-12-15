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
        let depth = draw(key, 4);
        (1.83 + 0.89 * draw(key, 3), 1.73 + 0.64 * depth * depth)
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
    let loft = inn || draw(key, 5) < 0.15 + 0.37 * (width - 1.8);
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
    custom: f32,
}

fn site(
    land: &Land,
    streets: &mut Streets,
    claims: &mut Vec<Claim>,
    lots: &mut Vec<Lot>,
    need: Need,
    family: u64,
) -> bool {
    claims.retain(|&c| clear(c, streets, lots));
    let price = |c: &Claim| {
        let at = c.lot.door;
        let frontage = streets.frontage[node(at)];
        let inland = if need.work == STALL {
            0.09 * at.dist(START)
        } else {
            0.
        };
        let water = if need.work == WELL_SIDE {
            0.
        } else {
            0.041 * at.dist(WELL_SIDE)
        };
        0.20 * at.dist(need.work)
            + need.custom * frontage
            + inland
            + water
            + 0.72 * c.earthwork
            + 2.15 * draw(family, c.key)
    };
    while let Some((index, _)) = claims
        .iter()
        .enumerate()
        .map(|(i, c)| (i, price(c)))
        .min_by(|a, b| a.1.total_cmp(&b.1))
    {
        let lot = claims.swap_remove(index).lot;
        // Test with its own walls in place. An otherwise attractive lot
        // cannot block its own doorstep or cut off a neighbour.
        if let Some(path) = streets.walk(land, lot.door, need.work, Some(lot.block)) {
            streets.occupy(lot.block);
            streets.use_path(&path, need.trips);
            lots.push(lot);
            return true;
        }
    }
    false
}

pub(super) fn grow(land: &Land, seed: u64) -> Plan {
    let fleet = 4 + stream(seed, 321) as u16 % 4;
    let mut lots = vec![mill()];
    let mut streets = Streets::new(land);
    streets.public(land, lots[terrain::MILL], fleet);

    let pool = |tag, count, inn| {
        (0..count)
            .filter_map(|i| propose(land, stream(stream(seed, tag), i), inn))
            .collect::<Vec<_>>()
    };
    let tavern = Need {
        work: STALL,
        trips: 12,
        custom: 1.4,
    };
    assert!(
        site(
            land,
            &mut streets,
            &mut pool(121, 960, true),
            &mut lots,
            tavern,
            stream(seed, 122)
        ),
        "no inn on page {seed}"
    );
    streets.connect(land, lots[terrain::INN].door, START, 8);

    // Two households crew each boat. Shore handling, gardens and grinding
    // need their own households. Mix order independently of parcel shape.
    let mut needs = Vec::new();
    for i in 0..fleet {
        needs.push(Need {
            work: LANDING,
            trips: 6,
            custom: 0.52,
        });
        needs.push(Need {
            work: if i % 2 == 0 { land.beach } else { START },
            trips: 4,
            custom: 0.31,
        });
    }
    needs.extend(std::iter::repeat_n(
        Need {
            work: STALL,
            trips: 7,
            custom: 1.12,
        },
        2 + fleet as usize / 2,
    ));
    needs.extend(std::iter::repeat_n(
        Need {
            work: INTAKE,
            trips: 5,
            custom: 0.51,
        },
        3 + (stream(seed, 323) % 3) as usize,
    ));
    needs.extend(std::iter::repeat_n(
        Need {
            work: WELL_SIDE,
            trips: 3,
            custom: 0.32,
        },
        5 + (stream(seed, 324) % 3) as usize,
    ));
    let mut order: Vec<_> = (0..needs.len()).collect();
    order.sort_by_key(|&i| stream(stream(seed, 325), i as u64));
    let mut claims = pool(243, 11520, false);
    for i in order {
        if !site(
            land,
            &mut streets,
            &mut claims,
            &mut lots,
            needs[i],
            stream(seed, 500 + i as u64),
        ) {
            break;
        }
    }
    // Household water runs and market days add foot traffic and shortcuts
    // across the surviving open land after growth has stopped.
    for (index, lot) in lots.iter().enumerate() {
        let destination = if stream(seed, 821 + index as u64).is_multiple_of(3) {
            STALL
        } else {
            WELL_SIDE
        };
        streets.connect(land, lot.door, destination, 2);
    }
    let wear = streets.wear(land, &lots);
    Plan { lots, wear }
}
