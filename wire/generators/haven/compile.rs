//! Allocation on the pre-wall watershed. Only the resulting land use and
//! shallow pool bed are consumed during play.
use wire::{haven::format, worlds};

mod approach;
mod farming;
mod habitat;
mod pond;
mod survey;
#[cfg(test)]
mod tests;
use survey::{BLOCKED, Land, index};

fn page(seed: u64, out: &mut Vec<u8>) -> [usize; 4] {
    let before = out.len();
    let mut land = Land::survey(seed);
    let access = land.access(|_| true);
    let exterior = access
        .iter()
        .zip(&land.cells)
        .filter(|&(cost, cell)| *cost != BLOCKED && !cell.reserved)
        .count()
        * (wire::region::STEP as usize).pow(2);
    assert!(
        exterior >= habitat::REQUIRED.iter().sum::<usize>() + 2200 + 900,
        "world {seed} has {exterior} m² of accessible dry ground beyond the maze. Increase the connected exterior in the watershed."
    );
    let fields = farming::candidates(&land, &access);
    let (pond, farm, [forest, plain], walk) =
        pond::Pond::fit(&mut land, &access, &fields, habitat::fit);
    let areas = audit(&land, &walk, &pond, farm, forest.area, plain.area);
    out.extend(seed.to_le_bytes());
    for value in [
        pond.centre.x,
        pond.centre.z,
        pond.stage,
        pond.radius,
        forest.centre.x,
        forest.centre.z,
        plain.centre.x,
        plain.centre.z,
        farm.x,
        farm.z,
    ] {
        assert!(value.is_finite());
        out.extend(value.to_le_bytes());
    }
    out.extend(forest.mask);
    out.extend(plain.mask);
    out.extend(pond.bank);
    assert_eq!(out.len() - before, format::ROW);
    println!(
        "island {seed} reached {exterior} m² beyond the maze, habitat m² {areas:?} · pond {:?} · forest {:?} · grass {:?} · field {farm:?}",
        pond.centre, forest.centre, plain.centre
    );
    areas
}

fn audit(
    land: &Land,
    access: &[u32],
    pool: &pond::Pond,
    farm: wire::P,
    trees: usize,
    grass: usize,
) -> [usize; 4] {
    use wire::{haven::FIELD_HALF, region::STEP};
    let mut water = 0;
    let mut field = 0;
    for (i, &d) in access.iter().enumerate() {
        if d == BLOCKED {
            continue;
        }
        let q = survey::point(i);
        let delta = q - farm;
        if delta.x.abs() < FIELD_HALF.x && delta.z.abs() < FIELD_HALF.z {
            field += 1;
        }
        if q.dist(pool.centre) < pool.radius - 4. {
            let depth = pool.stage - land.cells[i].y;
            assert!(
                depth > 0. && depth < 0.8,
                "world {} invalid wading depth {depth} at {q:?}",
                land.seed
            );
            water += 1;
        }
    }
    assert_ne!(access[index(farm).unwrap()], BLOCKED);
    let unit = (STEP as usize).pow(2);
    let areas = [trees, grass, field * unit, water * unit];
    assert!(
        areas
            .iter()
            .zip([habitat::REQUIRED[0], habitat::REQUIRED[1], 2200, 900])
            .all(|(&actual, required)| actual >= required),
        "world {} connected habitat area {areas:?}",
        land.seed
    );
    areas
}

pub fn build() {
    if std::env::args().nth(1).as_deref() == Some("--feasibility") {
        // Compare every island, including the failures. This mode never
        // writes a partial pack or substitutes an island in the release.
        let mut failures = Vec::new();
        for &seed in worlds::installed() {
            if std::panic::catch_unwind(|| page(seed, &mut Vec::new())).is_err() {
                failures.push(seed);
            }
        }
        assert!(failures.is_empty(), "infeasible islands {failures:?}");
        return;
    }
    if std::env::args().nth(1).as_deref() == Some("--audit") {
        for &seed in worlds::installed() {
            let land = Land::survey(seed);
            let cost = land.access(|_| true);
            let mut counts = [0usize; 4];
            for (cell, &walk) in land.cells.iter().zip(&cost) {
                if cell.dry && !cell.reserved {
                    counts[0] += 4;
                    if walk != BLOCKED {
                        counts[1] += 4;
                        if cell.grade <= 0.62 {
                            counts[2] += 4;
                        }
                        if cell.grade <= 0.48 {
                            counts[3] += 4;
                        }
                    }
                }
            }
            println!("exterior {seed} [dry, reached, grade62, grade48] {counts:?}");
        }
        return;
    }
    std::fs::write(std::env::args().nth(1).unwrap(), bake()).unwrap();
}

pub fn bake() -> Vec<u8> {
    let ids = worlds::installed();
    let mut bytes = format::MAGIC.to_vec();
    bytes.extend(format::header(ids.len()));
    let mut ranges = [(); 4].map(|_| Vec::new());
    for &seed in ids {
        let areas = page(seed, &mut bytes);
        for (values, n) in ranges.iter_mut().zip(areas) {
            values.push((n, seed));
        }
    }
    for (name, mut values) in ["forest", "pasture", "field", "wading core"]
        .into_iter()
        .zip(ranges)
    {
        values.sort_unstable();
        println!(
            "{name} min / median / max (m², world) {:?} {:?} {:?}",
            values[0],
            values[values.len() / 2],
            values.last().unwrap()
        );
    }
    bytes.extend(blake3::hash(&bytes).as_bytes());
    assert_eq!(bytes.len(), 48 + ids.len() * format::ROW);
    assert!(bytes.len() <= format::LIMIT);
    bytes
}
