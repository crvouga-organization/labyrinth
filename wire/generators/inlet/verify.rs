//! Certify the serialized triangles separately from the search.
use super::*;

fn rivers(seed: u64, land: &Land, page: Page) {
    assert!(
        !land.rivers.is_empty(),
        "island {seed} has no perennial water"
    );
    for course in &land.rivers {
        let mouth = course[0];
        assert!(
            (mouth.level - SEA).abs() < 0.001 && land.height(mouth.at) < SEA,
            "outlet misses sea on island {seed} at {:?}",
            mouth.at
        );
        for pair in course.windows(2) {
            let [a, b] = [pair[0], pair[1]];
            assert!(
                b.level > a.level && a.discharge >= b.discharge && b.discharge > 0.,
                "reversed flow on {seed} at {:?}",
                b.at
            );
            let wet = |q: P, _: f32| {
                let tri = Triangle::at(q).unwrap();
                page.water(tri).is_some() && page.flow(tri).is_some_and(|v| v.len() > 0.)
            };
            assert!(
                wet(a.at, 0.) && wet(b.at, 1.) && navigation::clear(a.at, b.at, wet),
                "interrupted channel on {seed} between {:?} and {:?}",
                a.at,
                b.at
            );
        }
    }
}

pub(super) fn certify(seed: u64, land: &Land, plan: &choices::Plan, page: Page) {
    let s = plan.site;
    assert_eq!(page.site(), s);
    assert_eq!(page.frame(), land.frame);
    assert_eq!(page.0[..8], seed.to_le_bytes());
    assert_eq!(s.origin, point(node(s.origin)));
    assert!(inside(s.origin - HALF) && inside(s.origin + HALF));
    assert!((land.frame.north.len() - 1.).abs() < 0.00001);
    for (i, c) in land.cells.iter().enumerate() {
        let q = point(i);
        let tri = Triangle::at(q).unwrap();
        assert!(c.h.is_finite());
        assert_eq!(page.ground(tri), c.h);
        assert_eq!(
            page.stage(tri),
            (c.stage != NO_RIVER).then(|| elevation(c.stage))
        );
        assert_eq!(soil_code(page.soil(tri)), soil_code(c.soil));
        if q.x.abs() == EAST || q.z.abs() == NORTH {
            assert_eq!(c.h, country::SEABED, "exposed grid edge on {seed} at {q:?}");
        }
    }
    rivers(seed, land, page);
    assert!(plan.lots >= 26 && plan.trade > 0.);
    assert!(access::contains(s.origin, choices::door(s.wheel), 4.));
    for q in [s.landing, s.well, s.market, s.exit, s.wheel, s.bridge] {
        assert!(access::contains(s.origin, q, 4.));
        assert_eq!(q * 2., p((q.x * 2.).round(), (q.z * 2.).round()));
    }
    for q in [
        s.landing,
        s.market,
        s.well,
        s.exit,
        s.beacon,
        choices::door(s.wheel),
    ] {
        let tri = Triangle::at(q).unwrap();
        assert!(page.water(tri).is_none() && page.ground(tri) > SEA);
        assert!(land.frame.game(land.frame.geographic(q)).dist(q) < 0.0002);
    }
    for q in [s.wheel, s.bridge] {
        let tri = Triangle::at(q).unwrap();
        assert!(page.water(tri).is_some());
        assert!(page.flow(tri).unwrap().z < 0.);
    }
    for q in [s.market, s.well] {
        assert!(page.soil(Triangle::at(q).unwrap()).flood <= 0.19);
    }
    assert_eq!(s.across, p(1., 0.));
    assert!(choices::banks(land, s.bridge, s.across).is_some());
    // The deck and four metres of approach beyond each bearing.
    for (at, half) in [
        (s.wheel + MILL_OFFSET, MILL_HALF),
        (s.wheel, p(0.95, 2.2)),
        (s.well, p(0.94, 0.94)),
        (s.market, p(1.2, 1.5)),
        (s.beacon, p(2.2, 2.2)),
    ] {
        let d = at - s.bridge;
        assert!(
            d.x.abs() >= 9. + half.x || d.z.abs() >= 1.65 + half.z,
            "bridge approach blocked on {seed} at {at:?}"
        );
    }
    assert!(navigation::depth(land, s.landing) >= navigation::DRAFT);
    assert!((land.height(s.landing) - DECK).abs() <= 0.50);
    assert!(
        access::patch(
            land,
            s.landing + p(0., 3.),
            p(harbor::PIER_HALF.x, 3.),
            0.19
        )
        .is_some()
    );
    assert!(
        access::patch(land, s.exit + p(0., 2.), p(1.5, 2.), 0.32).is_some_and(|(_, g)| g <= 0.4)
    );
    assert!(navigation::seen(land, s.beacon, s.landing));
    assert!(plan.marked > 0 && plan.marked <= plan.hazards);
    let m = plan.mill;
    assert!(m.head >= 0.48 && m.power >= 1. && m.flow > 0.);
    assert!(access::patch(land, m.at + MILL_OFFSET, MILL_HALF, 0.67).is_some());
    assert!(choices::sweep(land, s.wheel));
    let a = plan.port;
    let q = a.geographic();
    let r = plan.reach;
    assert!(r.haul >= s.exit.dist(r.gate) - 0.01);
    assert!(r.valleys >= 2);
    eprintln!("CARGO {seed} {:.1} {}", r.haul, r.valleys);
    let mask = bays::on_terrain(|q| {
        let t = Triangle::at(q).unwrap();
        (page.ground(t), page.water(t).is_some())
    });
    assert_eq!(r.bays, mask.iter().filter(|&&ok| ok).count());
    let arm = bays::intake(&mask);
    assert!(bays::apron(&arm, r.gate));
    eprintln!("INTAKE {seed} {}", arm.iter().filter(|&&ok| ok).count());
    let country = outskirts::Ways::new(land, s).reach(p(0., 0.), &mask, true);
    assert_eq!(country.area, r.exterior);
    assert!(mask[wire::valley::grid::index(r.gate).unwrap()]);
    eprintln!("REJECTIONS {seed} {:?}", plan.rejected);
    eprintln!(
        "RESERVE {seed} {} {} {:.1} {} {} {} {}",
        r.bays, r.exterior, r.gap, r.gate.x, r.gate.z, r.plots, r.pond
    );
    assert!(
        r.bays >= reserve::MIN_BAYS
            && r.gap >= reserve::GAP
            && r.exterior >= outskirts::MIN_AREA
            && r.plots > 0
    );
    eprintln!(
        "FRAME {seed} {} {} {} {} {} {} {} {} {} {} {:.1} {} {:.1} {}",
        s.landing.x,
        s.landing.z,
        s.origin.x,
        s.origin.z,
        s.exit.x,
        s.exit.z,
        r.low.x,
        r.high.x,
        r.low.z,
        r.high.z,
        r.closest,
        r.area,
        land.height(p(0., 0.)) - SEA,
        r.choices
    );
    for z in (-38..=56).step_by(2) {
        for x in (-28..=28).step_by(2) {
            assert!(access::dry(land, p(x as f32, z as f32), 1.));
        }
    }
    eprintln!(
        "{seed} shore ({:.1}, {:.1}) {}/{} score {:.1} fetch {:.1} m depth {:.2} m fresh {:.1} m dry {:.2} fertility {:.2} grade {:.2} wheel ({}, {}) flow {:.2} m³/s head {:.2} m gross {:.2} kW light ({}, {}) hazards {}/{} trips {} lots {} rivers {}",
        q.x,
        q.z,
        plan.rank,
        plan.prospects,
        a.score,
        a.fetch,
        a.depth,
        a.fresh,
        a.dry,
        a.fertility,
        a.grade,
        s.wheel.x,
        s.wheel.z,
        m.flow,
        m.head,
        m.power,
        s.beacon.x,
        s.beacon.z,
        plan.marked,
        plan.hazards,
        plan.trade,
        plan.lots,
        land.rivers.len()
    );
}
