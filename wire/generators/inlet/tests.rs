use super::*;

fn bytes(seed:u64,land:&Land,site:Site)->Vec<u8> {
    let mut out=Vec::with_capacity(PAGE);
    land.write(seed,site,&mut out);
    out
}

#[test]
fn a_reef_anywhere_in_the_hull_sweep_disqualifies_the_original_port() {
    let seed=1;
    let mut land=river::drain(seed,&geology::erode(seed),0.);
    let chosen=choices::settle(&land,None).unwrap();
    let landing=chosen.site.landing;
    let a=navigation::berth(landing);
    assert!(navigation::depth(&land,landing)>=navigation::DRAFT);
    for distance in [0.,navigation::RUN*0.5,navigation::RUN] {
        let i=node(a-p(0.,distance));
        let original=land.cells[i].h;
        land.cells[i].h=SEA-0.4;
        assert!(navigation::depth(&land,landing)<navigation::DRAFT);
        assert!(!navigation::harbors(&land).iter().any(|p|p.at==landing));
        land.cells[i].h=original;
    }
    assert_eq!(choices::settle(&land,None).unwrap().site,chosen.site);
}

#[test]
fn changing_the_landing_cannot_move_the_preexisting_bed() {
    let seed=7;
    let land=river::drain(seed,&geology::erode(seed),0.);
    let base=choices::settle(&land,None).unwrap();
    let before=bytes(seed,&land,base.site);
    let changed=choices::settle(&land,Some(base.site.landing)).unwrap();
    let after=bytes(seed,&land,changed.site);
    assert_eq!(&before[HEADER..],&after[HEADER..]);
    assert!(base.site.landing.dist(changed.site.landing)>=12.);
    assert!(base.site.market!=changed.site.market || base.site.bridge!=changed.site.bridge);
    // Replay from an independently rebuilt geological surface.
    let replay=river::drain(seed,&geology::erode(seed),0.);
    let original=choices::settle(&replay,None).unwrap();
    assert_eq!(before,bytes(seed,&replay,original.site));
    verify::certify(seed,&replay,&original,Page(&before));
    eprintln!("trade closure {seed}: {:?} -> {:?}",base.site,changed.site);
}

#[test]
fn moving_the_water_bearing_seam_moves_the_wheel_but_leaves_distal_rock_intact() {
    let seed=7;
    let rock=geology::erode(seed);
    let control=river::drain(seed,&rock,0.);
    let diverted=river::drain(seed,&rock,12.);
    let a=choices::settle(&control,None).unwrap().site;
    let b=choices::settle(&diverted,None).unwrap().site;
    assert_ne!(a.wheel,b.wheel);
    assert_ne!(a.bridge,b.bridge);
    assert!(control.water(a.wheel).is_some() && diverted.water(b.wheel).is_some());
    let mut unchanged=0;
    for i in 0..CELLS {
        let first=&control.cells[i];
        let second=&diverted.cells[i];
        if first.stage==NO_RIVER && second.stage==NO_RIVER {
            assert_eq!(first.h,second.h);
            unchanged+=1;
        }
    }
    assert!(unchanged>CELLS*9/10);
    eprintln!("groundwater shift {seed}: {a:?} -> {b:?}; {unchanged} unaffected vertices");
}

#[test]
fn triangles_choose_the_survey_diagonal_even_at_the_perimeter() {
    assert!(Triangle::at(p(EAST+0.1,NORTH)).is_none());
    assert!(Triangle::at(p(f32::NAN,SOUTH)).is_none());
    let a=node(p(0.,-300.));
    let height=|i|if i==a+WIDTH+1 {4.} else {0.};
    assert_eq!(Triangle::at(p(0.5,-298.5)).unwrap().sample(height),1.);
    assert_eq!(Triangle::at(p(1.5,-299.5)).unwrap().sample(height),1.);
    assert_eq!(Triangle::at(p(EAST,NORTH)).unwrap().sample(|i|i as f32),(CELLS-1) as f32);
    assert!(Triangle::at(p(1.9999999,-299.)).unwrap().weight.iter().all(|&w| w>=0.));
}
