use super::*;
pub(super) fn certify(seed: u64, land: &Land, plan: &choices::Plan, page: Page) {
    let s = plan.site;
    assert_eq!(page.site(), s);
    for q in [s.wheel, s.bridge] {
        let tri = Triangle::at(q).unwrap();
        assert!(page.water(tri).is_some());
        assert!(page.flow(tri).unwrap().z < 0.);
        assert!(page.soil(tri).moisture > 0.);
    }
    let m = plan.mill;
    let a = plan.port;
    eprintln!(
        "{seed}: shore ({}, {}) fetch {:.1} depth {:.2} score {:.2} fresh {:.1} dry {:.2} grade {:.2}, wheel ({}, {}) flow {:.2} head {:.2} power {:.2}, light ({}, {}) hazards {}/{}, trade {} lots {} river {}",
        s.landing.x,
        s.landing.z,
        a.fetch,
        a.depth,
        a.score,
        a.fresh,
        a.dry,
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
        land.river.len()
    );
}
