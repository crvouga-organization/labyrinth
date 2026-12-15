use super::*;
use wire::{
    husbandry::{Farm, journey},
    port,
};

#[derive(Debug)]
pub enum Rejection {
    Overtime,
    Footing(P),
}

pub fn in_time(loaded_seconds: f32, round_metres: f32) -> bool {
    loaded_seconds < journey::DAYLIGHT && journey::seconds(round_metres, 0.) < journey::DAYLIGHT
}

/// Exercise continuous steps between cells. No snapping a traveller back
/// onto a line when a sign changes, and no forgiving an impassable bend.
fn walk(seed: u64, f: &Farm, a: P, b: P) -> Result<(), Rejection> {
    let mut here = a;
    let length = f.metres(a, b);
    assert!(
        length.is_finite(),
        "island {seed} unreachable {a:?} to {b:?}"
    );
    for _ in 0..((length + 4.) * 20.) as usize {
        if here.dist(b) < 0.12 {
            return Ok(());
        }
        let aim = f.lead(here, b, None).expect("missing walking heading");
        let next = here + (aim - here).unit() * 0.10;
        if !f.clear_line(here, next) {
            // An otherwise valid centreline can clip a corner on the
            // continuous approach. Its last cell cannot safely support a turn.
            return Err(Rejection::Footing(here));
        }
        let h = port::floor(seed, next);
        if survey::wet(seed, next, h).is_some() {
            return Err(Rejection::Footing(next));
        }
        here = next;
    }
    panic!("island {seed} stalled {a:?} to {b:?} at {here:?}");
}

pub fn page(seed: u64, f: &Farm, cells: usize) -> Result<(), Rejection> {
    let streets = lanes::streets(seed);
    assert_eq!(f.town, streets.destination(SILL));
    assert_eq!(f.rows[1], haven::site(seed).farm);
    let bank = port::floor(seed, f.drink);
    assert!((0. ..=0.14).contains(&(bank - f.water_y)));
    assert_eq!(
        survey::wet(seed, f.water, port::floor(seed, f.water)),
        Some(f.water_y)
    );
    for i in 0..stock::COUNT {
        assert!(f.clear_line(f.shelter, stock::bed(f.shelter, f.outward, i)));
    }
    for q in f.graze {
        assert!(f.clear_line(f.pasture, q));
    }
    for q in stock::posts(f.shelter, f.outward)
        .into_iter()
        .chain([stock::manger(f.shelter, f.outward)])
    {
        assert!(!f.clear(q));
    }
    let street_out = street(streets, HOMES + f.farmer, SILL);
    let street_back = street(streets, SILL, HOMES + f.farmer);
    let out = f.metres(f.town, f.rows[1]);
    let back = f.metres(f.rows[1], f.town);
    let legs = [
        f.town, f.shelter, f.drink, f.rows[0], f.rows[1], f.rows[2], f.town,
    ];
    let circuit = legs.windows(2).map(|w| f.metres(w[0], w[1])).sum::<f32>();
    let water = f.metres(f.pasture, f.drink);
    let mill = street(streets, SILL, lanes::MILL);
    let loaded = wire::husbandry::journey::seconds(street_out + out, back + mill);
    let day = street_out + street_back + circuit;
    println!(
        "island={seed} cells={cells} farmer={} field_m={out:.1} water_m={water:.1} circuit_m={circuit:.1} home_m={day:.1} loaded_s={loaded:.1}",
        f.farmer
    );
    // Separate dry estimates for a grain delivery and a stock round.
    // Actual departure, available daylight and burden belong to the worker.
    if !in_time(loaded, day) {
        return Err(Rejection::Overtime);
    }
    for pair in legs.windows(2) {
        walk(seed, f, pair[0], pair[1])?;
        walk(seed, f, pair[1], pair[0])?;
    }
    for (a, b) in [
        (f.pasture, f.drink),
        (f.shelter, f.pasture),
        (f.town, f.rows[1]),
    ] {
        walk(seed, f, a, b)?;
        walk(seed, f, b, a)?;
    }
    Ok(())
}
