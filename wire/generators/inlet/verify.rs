//! Certify the serialized triangles and addresses. The downstream town
//! workshop independently fits and sweeps the final footways and buildings.
use super::*;

fn river(seed:u64,land:&Land,page:Page) {
    assert!(land.river.len()>=10,"short river on {seed}");
    let root=land.river[0];
    assert!((root.level-SEA).abs()<0.001 && land.height(root.at)<SEA,
        "outlet misses the sea on {seed}");
    for pair in land.river.windows(2) {
        let [a,b]=[pair[0],pair[1]];
        assert!(b.level>a.level && a.discharge>=b.discharge && b.discharge>0.,
            "reversed flow or loss on {seed} at {:?}",b.at);
        // Ground and stage are affine on the same triangles. Check all
        // crossings of triangle boundaries, not just the nominal sections.
        let wet=|q:P,_:f32| {
            let tri=Triangle::at(q).unwrap();
            page.water(tri).is_some() && page.flow(tri).is_some_and(|v|v.z<0.)
        };
        assert!(wet(a.at,0.) && wet(b.at,1.) && navigation::clear(a.at,b.at,wet),
            "broken river on {seed} between {:?} and {:?}",a.at,b.at);
    }
}

pub(super) fn certify(seed:u64, land:&Land, plan:&choices::Plan, page:Page) {
    let s=plan.site;
    assert_eq!(page.site(),s);
    assert_eq!(page.0[..8],seed.to_le_bytes());
    assert_eq!(s.origin,point(node(s.origin)));
    assert!(inside(s.origin-HALF) && inside(s.origin+HALF) && s.origin.z+HALF.z<NORTH);
    for (i,c) in land.cells.iter().enumerate() {
        let q=point(i);
        let tri=Triangle::at(q).unwrap();
        assert!(c.h.is_finite());
        assert_eq!(page.ground(tri),c.h);
        if q.x==WEST || q.x==EAST || q.z==NORTH || q.z==SOUTH {
            assert_eq!(c.h.to_bits(),country::survey(seed,q.x,q.z).to_bits(),"seam on {seed} at {q:?}");
        }
        if q.z==SOUTH {assert!(c.h<SEA);}
    }
    river(seed,land,page);
    assert!(plan.lots>=20 && plan.trade>0.);
    assert!(access::contains(s.origin,choices::door(s.wheel),4.));
    for q in [s.landing,s.well,s.market,s.exit,s.wheel,s.bridge] {
        assert!(access::contains(s.origin,q,4.));
        assert_eq!(q*2.,p((q.x*2.).round(),(q.z*2.).round()));
    }
    for q in [s.landing,s.market,s.well,s.exit,s.beacon,choices::door(s.wheel)] {
        let tri=Triangle::at(q).unwrap();
        assert!(page.water(tri).is_none() && page.ground(tri)>SEA);
    }
    for q in [s.wheel,s.bridge] {
        let tri=Triangle::at(q).unwrap();
        assert!(page.water(tri).is_some());
        assert!(page.flow(tri).unwrap().z<0.);
    }
    for q in [s.market,s.well] {
        assert!(page.soil(Triangle::at(q).unwrap()).flood<=0.19);
    }
    assert!(s.across.len()==1. && s.across.x*s.across.z==0.);
    assert!(choices::banks(land,s.bridge,s.across).is_some());
    // Include a four-metre approach beyond each abutment and the full
    // 3.30 m deck width. No civic footprint may occupy the travel strip.
    let along=p(-s.across.z,s.across.x);
    for (at,half) in [
        (s.wheel+MILL_OFFSET,MILL_HALF),(s.wheel,p(1.7,1.7)),
        (s.well,p(0.94,0.94)),(s.market,p(1.2,1.5)),(s.beacon,p(2.2,2.2))
    ] {
        let d=at-s.bridge;
        assert!(d.dot(s.across).abs()>=9.+half.dot(s.across).abs()
            || d.dot(along).abs()>=1.65+half.dot(along).abs(),
            "bridge approach blocked on {seed} at {at:?}");
    }
    assert!(navigation::depth(land,s.landing)>=navigation::DRAFT);
    assert!((land.height(s.landing)-DECK).abs()<=0.50);
    assert!(access::patch(land,s.landing+p(0.,3.),p(1.55,3.),0.19).is_some());
    assert!(access::patch(land,s.exit+p(0.,2.),p(1.5,2.),0.32).is_some_and(|(_,g)|g<=0.4));
    assert!(navigation::seen(land,s.beacon,s.landing));
    assert!(plan.marked>0 && plan.marked<=plan.hazards);
    let m=plan.mill;
    assert!(m.head>=0.48 && m.power>=1. && m.flow>0.);
    assert!(access::patch(land,m.at+MILL_OFFSET,MILL_HALF,0.67).is_some());
    let a=plan.port;
    eprintln!("{seed}: shore ({}, {}) ranked {}/{} fetch {:.1}m depth {:.2}m fresh {:.1}m dry {:.2} grade {:.2}, wheel ({}, {}) flow {:.2}m³/s head {:.2}m gross {:.2}kW, light ({}, {}) hazards {}/{}, trips {} lots {}",s.landing.x,s.landing.z,plan.rank,plan.prospects,a.fetch,a.depth,a.fresh,a.dry,a.grade,s.wheel.x,s.wheel.z,m.flow,m.head,m.power,s.beacon.x,s.beacon.z,plan.marked,plan.hazards,plan.trade,plan.lots);
}
