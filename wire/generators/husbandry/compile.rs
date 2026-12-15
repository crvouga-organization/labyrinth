//! Bake field access after the town, woodland and outcrops have occupied
//! the island. The model follows the settlement's reverse cost fields and
//! Galin et al., Procedural Generation of Roads in a Virtual Environment.
mod holding;
mod survey;
mod verify;

use std::collections::BTreeMap;
use survey::{Land, N, NO_PATH, Paths};
use wire::{
    P, haven,
    husbandry::format::{self, Cell, GOALS, LIMIT, MAGIC},
    lanes::{self, HOMES, SILL, Streets},
    p, stock,
    terrain::town,
    worlds,
};

fn street(bank: Streets<'_>, from: usize, to: usize) -> f32 {
    let mut i = bank.grid.cell(bank.destination(from)).unwrap();
    let mut length = 0.;
    for _ in 0..bank.grid.cells() {
        let j = bank.next(i, to, 1);
        if i == j {
            assert_eq!(bank.grid.position(i), bank.destination(to));
            return length;
        }
        length += bank.grid.position(i).dist(bank.grid.position(j));
        i = j;
    }
    panic!("street field cycle")
}

fn farmer(bank: Streets<'_>) -> usize {
    (0..lanes::HOUSEHOLDS)
        .filter(|&i| {
            bank.household(i)
                .is_some_and(|h| h.work == town::Trade::Grain)
        })
        .min_by_key(|&i| {
            let home = bank.household(i).unwrap();
            let walk = street(bank, HOMES + i, SILL);
            (
                (walk * 1000.).round() as u32,
                home.trips.div_ceil(u16::from(home.adults())),
            )
        })
        .expect("a staffed grain holding")
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Access {
    Gate,
    Circuit,
}

// Town to fold, bank to the first drill, last drill back to town.
// Keep the stock round's actual extra links in both routing and wear.
const LINKS: [(usize, usize); 3] = [(0, 6), (7, 2), (4, 0)];

fn journeys(grain: u32, flock: u32, access: Access) -> impl Iterator<Item = (usize, usize, u32)> {
    // One outward and one return passage per trip. The census gives
    // household journeys. Each animal accompanies the daily water walk.
    [
        (0, 1, grain),
        (1, 4, grain),
        (
            1,
            6,
            if flock > 0 && access == Access::Gate {
                grain
            } else {
                0
            },
        ),
        (6, 5, flock),
        (5, 7, flock),
        (6, 7, u32::from(flock > 0)),
    ]
    .into_iter()
    .chain(
        LINKS
            .into_iter()
            .map(move |(a, b)| (a, b, u32::from(flock > 0 && access == Access::Circuit))),
    )
}

fn reserve(land: &Land, mask: &mut [bool], path: &Paths, start: usize) {
    for i in path.walk(start) {
        for j in land.rect(land.at(i), p(1.5, 1.5)) {
            mask[j] = true;
        }
    }
}

fn corridors(land: &mut Land, stops: [usize; GOALS], access: Access) {
    let mut mask = vec![false; N];
    for (start, destinations) in [(1, &[0, 4, 6][..]), (5, &[6, 7][..])] {
        let walk = land.paths([stops[start]]);
        for &goal in destinations {
            reserve(land, &mut mask, &walk, stops[goal]);
        }
    }
    if access == Access::Circuit {
        for (a, b) in LINKS {
            reserve(land, &mut mask, &land.paths([stops[b]]), stops[a]);
        }
    }
    for (g, half) in [(5, 5.5), (6, 3.5)] {
        for i in land.rect(land.at(stops[g]), p(half, half)) {
            mask[i] = true;
        }
    }
    // The least-effort walk can favour one edge of a cultivated lane.
    // Keep all its dry, passable shoulders in the same sparse field.
    let lane = wire::husbandry::PASSING_WIDTH;
    for i in land.rect(land.farm, p(lane, haven::FIELD_HALF.z)) {
        if ((land.at(i).x - land.farm.x) * land.crop_side) <= 0. {
            mask[i] = true;
        }
    }
    for (i, &inside) in mask.iter().enumerate() {
        if !inside {
            land.y[i] = f32::INFINITY;
        }
    }
    land.link();
    // Dilation can catch a disconnected patch across a wall or stream.
    let reachable = land.paths([stops[0]]);
    for (i, &d) in reachable.effort.iter().enumerate() {
        if d == NO_PATH {
            land.y[i] = f32::INFINITY;
        }
    }
    land.link();
}

type Traffic = BTreeMap<(u16, u16), u32>;

fn fields(
    land: &Land,
    stops: [usize; GOALS],
    grain: u32,
    flock: u32,
    access: Access,
) -> (Vec<Cell>, Traffic) {
    let mut ids = vec![u16::MAX; N];
    let mut cells = Vec::new();
    for (i, id) in ids.iter_mut().enumerate() {
        if land.exits[i] == 0 {
            continue;
        }
        *id = u16::try_from(cells.len()).expect("rural cell budget");
        cells.push(Cell {
            key: format::key(land.at(i)),
            exits: land.exits[i],
            headings: [0; GOALS / 2],
        });
    }
    let mut pressure = Traffic::new();
    for (goal, &stop) in stops.iter().enumerate() {
        let paths = land.paths([stop]);
        for (i, &id) in ids.iter().enumerate() {
            if id != u16::MAX {
                cells[id as usize].headings[goal / 2] |= paths.direction[i] << (4 * (goal % 2));
            }
        }
        for (a, b, journeys) in journeys(grain, flock, access) {
            if journeys == 0 || (a != goal && b != goal) {
                continue;
            }
            let start = stops[if goal == b { a } else { b }];
            let mut i = ids[start];
            for k in paths.walk(start).skip(1) {
                let j = ids[k];
                *pressure.entry((i.min(j), i.max(j))).or_default() += journeys;
                i = j;
            }
        }
    }
    (cells, pressure)
}

fn encode(out: &mut Vec<u8>, cells: &[Cell], pressure: &Traffic) {
    out.extend(
        u16::try_from(cells.len())
            .expect("rural cell budget")
            .to_le_bytes(),
    );
    for cell in cells {
        for v in cell.key {
            out.extend(v.to_le_bytes());
        }
        out.push(cell.exits);
        out.extend(cell.headings);
    }
    out.extend(
        u16::try_from(pressure.len())
            .expect("tread budget")
            .to_le_bytes(),
    );
    for (&(a, b), &n) in pressure {
        // More regular journeys widen the beaten strip. Once compacted
        // the next pass exposes less new soil than the first.
        out.extend(a.to_le_bytes());
        out.extend(b.to_le_bytes());
        out.push((40 + 7 * n.isqrt()).min(100) as u8);
        out.push((255 * n / (n + 5)) as u8);
    }
}

struct Duty {
    town: P,
    farmer: usize,
    grain: u32,
}

fn proposal(
    mut land: Land,
    duty: &Duty,
    axis: P,
    holding: &holding::Holding,
    access: Access,
) -> Result<Vec<u8>, verify::Rejection> {
    let seed = land.seed;
    let gate = land.farm + axis * haven::FIELD_HALF.z;
    let stand = axis * (0.55 * haven::FIELD_HALF.z);
    let rows = [land.farm + stand, land.farm, land.farm - stand];
    holding::occupy(&mut land, holding);
    let drink = land.at(holding.bank.drink);
    let goals = [
        duty.town,
        gate,
        rows[0],
        rows[1],
        rows[2],
        holding.pasture,
        holding.shelter,
        drink,
    ];
    let stops = goals.map(|q| land.index(q));
    corridors(&mut land, stops, access);
    let (cells, pressure) = fields(&land, stops, duty.grain, stock::COUNT as u32, access);
    let mut out = seed.to_le_bytes().to_vec();
    out.push(duty.farmer as u8);
    out.push(u8::from(land.crop_side > 0.));
    for q in goals
        .into_iter()
        .chain([holding.bank.water, holding.outward])
        .chain(holding.graze)
    {
        out.extend(q.x.to_le_bytes());
        out.extend(q.z.to_le_bytes());
    }
    out.extend(holding.bank.level.to_le_bytes());
    encode(&mut out, &cells, &pressure);
    let mut data = out.as_slice();
    let farm = format::read(seed, &mut data);
    assert!(data.is_empty());
    verify::page(seed, &farm, cells.len())?;
    Ok(out)
}

fn fit(land: &Land, duty: &Duty) -> Result<Option<Vec<u8>>, P> {
    let town = land.index(duty.town);
    if land.exits[town] == 0 {
        return Ok(None);
    }
    let from_town = land.paths([town]);
    let gate = |axis: P| land.index(land.farm + axis * haven::FIELD_HALF.z);
    let mut axes = [p(0., 1.), p(0., -1.)];
    axes.sort_by_key(|&axis| from_town.effort[gate(axis)]);
    for axis in axes {
        if from_town.effort[gate(axis)] == NO_PATH {
            continue;
        }
        let from_gate = land.paths([gate(axis)]);
        // Prefer the existing holding and common field path. Try direct
        // connections before moving a fold or reversing the working aisle.
        for approach in [None, Some(&from_town)] {
            let Some(holding) = holding::choose(land, &from_gate, approach) else {
                continue;
            };
            for access in [Access::Gate, Access::Circuit] {
                if approach.is_some() && access == Access::Gate {
                    continue;
                }
                match proposal(land.clone(), duty, axis, &holding, access) {
                    Ok(page) => return Ok(Some(page)),
                    Err(verify::Rejection::Overtime) => {
                        eprintln!("island {} {access:?} exceeds daylight", land.seed);
                    }
                    Err(verify::Rejection::Footing(q)) => return Err(q),
                }
            }
        }
    }
    Ok(None)
}

#[cfg(test)]
fn page(seed: u64) -> Vec<u8> {
    holding(seed).expect("unreachable farm")
}

fn holding(seed: u64) -> Option<Vec<u8>> {
    let streets = lanes::streets(seed);
    let grain = town::history(seed)
        .unwrap()
        .households
        .iter()
        .filter(|h| h.work == town::Trade::Grain && h.residents != 0)
        .map(|h| u32::from(h.trips))
        .sum::<u32>();
    assert!(grain > 0, "island {seed} no historical farm demand");
    let duty = Duty {
        town: streets.destination(SILL),
        farmer: farmer(streets),
        grain,
    };
    for origin in Land::origins(seed, duty.town) {
        let mut land = Land::survey(seed, origin);
        loop {
            match fit(&land, &duty) {
                Ok(Some(page)) => return Some(page),
                Ok(None) => break,
                Err(q) => {
                    // A bend or shoreline can pass between dry corner
                    // samples. Exclude the measured contact and its body
                    // clearance before choosing a new path or bank.
                    eprintln!("island {seed} unsafe footing at {q:?}");
                    let i = land.index(q);
                    assert!(land.y[i].is_finite());
                    land.circle(q, 0.);
                    land.link();
                }
            }
        }
    }
    None
}

pub fn bake() -> Vec<u8> {
    try_bake().expect("no connected dry holding and grain delivery within daylight")
}

pub fn try_bake() -> Result<Vec<u8>, u64> {
    let mut data = MAGIC.to_vec();
    for &seed in worlds::installed() {
        data.extend(holding(seed).ok_or(seed)?);
    }
    data.extend(blake3::hash(&data).as_bytes());
    assert!(data.len() <= LIMIT, "rural pack {} bytes", data.len());
    Ok(data)
}

pub fn build() {
    std::fs::write(std::env::args().nth(1).expect("output path"), bake()).unwrap();
}

#[cfg(test)]
mod tests;
