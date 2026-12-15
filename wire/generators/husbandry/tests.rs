use super::*;
use wire::husbandry::site;

#[test]
fn connecting_the_round_saves_a_workday_without_skipping_a_stop() {
    // Hold the crop, fold, bank, household journey and terrain fixed.
    // Reproduce the measured long spur with an isolated flat site. The
    // same dry cells, crop aisle, doors and work are used in each proposal.
    let seed = worlds::id(0);
    let field = haven::site(seed).farm;
    let mut land = Land::survey(seed, field);
    land.y.fill(f32::INFINITY);
    land.wear.fill(0);
    for i in land.rect(field + p(-60., -40.), p(72., 70.)) {
        let d = land.at(i) - field;
        if d.z.abs() >= haven::FIELD_HALF.z
            || d.x.abs() >= haven::FIELD_HALF.x
            || (-wire::husbandry::PASSING_WIDTH..=0.).contains(&(d.x * land.crop_side))
        {
            land.y[i] = 1.;
        }
    }
    land.link();
    let stops = [
        p(-90., -94.),
        p(0., -20.),
        p(0., -11.),
        p(0., 0.),
        p(0., 11.),
        p(-109., -20.),
        p(-109., -29.),
        p(-120., -20.),
    ]
    .map(|q| land.index(field + q));
    let measure = |access| {
        let mut roads = land.clone();
        corridors(&mut roads, stops, access);
        let length = |a: usize, b: usize| {
            let path = roads.paths([stops[b]]);
            let mut previous = roads.at(stops[a]);
            path.walk(stops[a])
                .skip(1)
                .map(|i| {
                    let q = roads.at(i);
                    let step = previous.dist(q);
                    previous = q;
                    step
                })
                .sum::<f32>()
        };
        let day = [0, 6, 7, 2, 3, 4, 0]
            .windows(2)
            .map(|w| length(w[0], w[1]))
            .sum::<f32>()
            + 152.;
        let field = length(0, 3);
        assert_eq!(roads.exits[roads.index(roads.farm + p(9., 0.))], 0);
        (day, field)
    };
    let (spur, crop) = measure(Access::Gate);
    let (direct, same) = measure(Access::Circuit);
    assert!(!verify::in_time(446.6, 710.));
    assert!(!verify::in_time(446.6, spur));
    assert!(verify::in_time(446.6, direct));
    assert!(!verify::in_time(668.1, direct));
    assert!((crop - same).abs() < 0.01);
}

#[test]
fn sparse_lookup_preserves_pressure_out_to_both_shoulders_and_end_caps() {
    for &seed in worlds::installed() {
        let farm = site(seed);
        for t in farm.treads().step_by(7) {
            let d = (t.b - t.a).unit();
            let side = p(d.z, -d.x);
            for u in [d, side, side * -1.] {
                for r in [0., 0.7, 0.99, 1.1] {
                    let q = t.b + u * (r * t.half_width);
                    let expected = farm.treads().map(|s| s.wear(q)).fold(0., f32::max);
                    assert_eq!(farm.wear(q), expected, "island {seed} at {q:?}");
                }
            }
        }
        for q in farm.graze {
            assert!(farm.metres(farm.shelter, q).is_finite());
            assert_eq!(farm.lead(farm.pasture, q, None), Some(q));
        }
        let feed = stock::feeding_place(farm.shelter, farm.outward);
        let rack = stock::manger(farm.shelter, farm.outward);
        assert!(farm.clear_line(farm.shelter, feed));
        assert!(feed.dist(rack) <= stock::FEED_REACH);
    }
}

#[test]
fn changing_stock_demand_changes_hoof_wear_but_preserves_fields_and_routes() {
    let seed = worlds::id(0);
    let f = site(seed);
    let mut land = Land::survey(seed, haven::site(seed).farm);
    let gate = land.index(f.gate);
    let holding = holding::choose(&land, &land.paths([gate]), None).unwrap();
    holding::occupy(&mut land, &holding);
    let stops = [
        f.town, f.gate, f.rows[0], f.rows[1], f.rows[2], f.pasture, f.shelter, f.drink,
    ]
    .map(|q| land.index(q));
    corridors(&mut land, stops, Access::Gate);
    let grain = town::history(seed)
        .unwrap()
        .households
        .iter()
        .filter(|h| h.work == town::Trade::Grain && h.residents != 0)
        .map(|h| u32::from(h.trips))
        .sum();
    let (full, with) = fields(&land, stops, grain, stock::COUNT as u32, Access::Gate);
    let (empty, without) = fields(&land, stops, grain, 0, Access::Gate);
    assert_eq!(full.len(), empty.len());
    for (a, b) in full.iter().zip(empty) {
        assert_eq!((a.key, a.exits, a.headings), (b.key, b.exits, b.headings));
    }
    assert!(with.len() > without.len());
    let beside = |q: P, map: &Traffic| {
        map.iter()
            .filter(|&(&(a, b), _)| [a, b].iter().any(|&k| full[k as usize].at() == q))
            .map(|(_, &n)| n)
            .sum::<u32>()
    };
    assert!(beside(f.drink, &with) > beside(f.drink, &without));
    assert_eq!(beside(f.town, &with), beside(f.town, &without));
    assert!(beside(f.town, &with) > 0);
}

#[test]
fn a_blocked_path_has_a_real_shoulder_and_ripe_drills_stay_closed() {
    for &seed in worlds::installed() {
        let f = site(seed);
        let field = haven::site(seed);
        for dz in -19..=19 {
            for side in [-1., 1.] {
                let inset = if side == f.crop_side {
                    0.
                } else {
                    wire::husbandry::PASSING_WIDTH
                };
                let row = field.farm + p(side * (inset + 1.), dz as f32);
                assert!(!f.clear(row), "island {seed} accessible ripe crop {row:?}");
            }
        }
        let mut here = f.pasture;
        let blocker = f.pasture - f.outward * 3.;
        let mut closest = f32::INFINITY;
        for _ in 0..300 {
            let aim = f
                .lead(here, f.shelter, Some(blocker))
                .unwrap_or_else(|| panic!("island {seed} no detour from {here:?}"));
            let next = here + (aim - here).unit() * 0.08;
            assert!(f.clear_line(here, next));
            closest = closest.min(next.dist(blocker));
            here = next;
            if here.dist(f.shelter) < 0.12 {
                break;
            }
        }
        assert!(closest >= stock::BODY_RADIUS * 2.);
        assert!(
            here.dist(f.shelter) < 0.12,
            "island {seed} stalled at {here:?}"
        );
        let mut sheep = f.pasture;
        for _ in 0..2000 {
            if sheep.dist(f.drink) < 0.12 {
                break;
            }
            let aim = f.lead(sheep, f.drink, None).unwrap();
            sheep = sheep + (aim - sheep).unit() * 0.08;
            assert!(
                !field.field(sheep),
                "island {seed} drinking through the crop"
            );
        }
        assert!(sheep.dist(f.drink) < 0.12);
    }
}

#[test]
fn reader_rejects_stale_world_and_truncated_payload() {
    let seed = worlds::id(0);
    let bytes = page(seed);
    assert_eq!(bytes, page(seed));
    let read = |id, n| {
        format::read(id, &mut &bytes[..n]);
    };
    assert!(std::panic::catch_unwind(|| read(seed ^ 1, bytes.len())).is_err());
    assert!(std::panic::catch_unwind(|| read(seed, bytes.len() - 1)).is_err());
}
