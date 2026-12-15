use super::*;

#[test]
fn elder_bays_use_the_real_grid_and_all_internal_grades() {
    use wire::valley::grid;
    let height = SEA + 5.;
    let mask = bays::on_terrain(|_| (height, false));
    assert_eq!(mask.len(), grid::BAYS);
    for (i, &open) in mask.iter().enumerate() {
        assert_eq!(open, grid::centre(i).len() <= bays::REACH);
    }
    let center = grid::centre(grid::index(p(0., 0.)).unwrap());
    assert_eq!(center, p(0., -2.));
    assert!(bays::supported(|x, z| {
        assert!(x.abs() <= 2 && z.abs() <= 2);
        (height + 0.9 * x as f32, false)
    }));
    for x in -2..=2 {
        for z in -2..=2 {
            let wet = bays::supported(|u, v| (height, (u, v) == (x, z)));
            let ledge =
                bays::supported(|u, v| (height + if (u, v) == (x, z) { 1. } else { 0. }, false));
            assert!(!wet && !ledge);
        }
    }
    let cut = bays::on_terrain(|q| (height, q.x == 20.));
    assert!(cut[grid::index(p(-32., -2.)).unwrap()]);
    assert!(!cut[grid::index(p(32., -2.)).unwrap()]);
}

#[test]
fn loaded_access_checks_both_shoulder_lines_and_crossfall() {
    let mut land = Land {
        cells: vec![Cell::ground(SEA + 4.); CELLS],
        rivers: vec![],
        wind: p(0., 1.),
        frame: Frame {
            origin: p(0., 0.),
            north: p(0., 1.),
        },
    };
    let i = node(p(0., 0.));
    let j = i + WIDTH;
    assert!(exterior::strip(&land, i, j));
    land.cells[j + 1].stage = code(SEA + 5.);
    assert!(!exterior::strip(&land, i, j));
    land.cells[j + 1] = Cell::ground(SEA + 5.);
    assert!(!exterior::strip(&land, i, j));
    land.cells[i + 1] = Cell::ground(SEA + 5.);
    assert!(exterior::strip(&land, i, j));
    land.cells[i + 1] = Cell::ground(SEA + 5.11);
    assert!(!exterior::strip(&land, i, j));
}

#[test]
fn the_fine_yard_cannot_join_two_arms_of_the_maze() {
    use wire::valley::grid;
    let mut mask = vec![true; grid::BAYS];
    let intake = grid::index(p(0., -42.)).unwrap();
    let gate = p(0., -122.);
    assert!(bays::apron(&bays::intake(&mask), gate));
    mask[intake] = false;
    assert!(!bays::apron(&bays::intake(&mask), gate));
    mask[intake] = true;
    mask[grid::index(gate + p(0., grid::SPAN)).unwrap()] = false;
    assert!(!bays::apron(&bays::intake(&mask), gate));
    mask.fill(true);
    // The only connection from the intake now crosses the fine yard.
    for q in [p(-8., -42.), p(8., -42.), p(0., -50.)] {
        mask[grid::index(q).unwrap()] = false;
    }
    assert_eq!(bays::intake(&mask).into_iter().filter(|&v| v).count(), 1);
}

#[test]
fn post_reserve_access_needs_a_real_span_and_cannot_cross_an_occupied_neck() {
    use wire::valley::grid;
    let mut land = Land {
        cells: vec![Cell::ground(country::SEABED); CELLS],
        rivers: vec![],
        wind: p(0., 1.),
        frame: Frame {
            origin: p(0., 0.),
            north: p(0., 1.),
        },
    };
    for z in (-92..=-72).step_by(2) {
        for x in (-200..=200).step_by(2) {
            let c = &mut land.cells[node(p(x as f32, z as f32))];
            *c = Cell::ground(SEA + 4.);
            if x == 0 {
                c.h = SEA + 1.;
                c.stage = code(SEA + 2.);
            }
        }
    }
    let at = p(0., -82.);
    let s = Site {
        origin: at,
        exit: at - p(36., 0.),
        bridge: at,
        across: p(1., 0.),
        ..Default::default()
    };
    let ways = outskirts::Ways::new(&land, s);
    let mut bays = vec![false; grid::BAYS];
    let centre = p(0., 0.);
    let far = node(p(170., at.z));
    let near = node(p(70., at.z));
    let bank = ways.reach(centre, &bays, false);
    let crossed = ways.reach(centre, &bays, true);
    assert!(!bank.linked[far] && crossed.linked[far] && crossed.area > bank.area);
    bays[grid::index(p(104., at.z)).unwrap()] = true;
    let blocked = ways.reach(centre, &bays, true);
    assert!(blocked.linked[near] && !blocked.linked[far] && blocked.area < crossed.area);
    // Removing a bearing breaks the span even when both endpoint
    // vertices happen to be dry.
    land.cells[node(at + p(8., 0.))].stage = code(SEA + 5.);
    let broken = outskirts::Ways::new(&land, s);
    assert!(!broken.reach(centre, &bays, true).linked[near]);
}

fn bytes(seed: u64, land: &Land, site: Site) -> Vec<u8> {
    let mut out = Vec::with_capacity(PAGE);
    land.write(seed, site, &mut out);
    out
}

#[test]
fn compact_and_exact_at_the_waterline() {
    assert!(PAGE * PAGES + 40 < 80_000_000);
    assert!(PAGE * 38 + 40 < 80_000_000);
    assert_eq!(elevation(code(country::SEABED)), country::SEABED);
    assert_eq!(elevation(code(SEA)), SEA);
    for h in [SEA + 1.1325, 0., 7.4486, 43.776, 87.5] {
        assert!((elevation(code(h)) - h).abs() < 0.00101);
    }
}

#[test]
fn triangles_choose_the_survey_diagonal_even_at_the_perimeter() {
    assert!(Triangle::at(p(EAST + 0.1, NORTH)).is_none());
    assert!(Triangle::at(p(f32::NAN, SOUTH)).is_none());
    let a = node(p(0., -300.));
    let height = |i| if i == a + WIDTH + 1 { 4. } else { 0. };
    assert_eq!(Triangle::at(p(0.5, -298.5)).unwrap().sample(height), 1.);
    assert_eq!(Triangle::at(p(1.5, -299.5)).unwrap().sample(height), 1.);
    assert_eq!(
        Triangle::at(p(EAST, NORTH)).unwrap().sample(|i| i as f32),
        (CELLS - 1) as f32
    );
    assert!(
        Triangle::at(p(1.9999999, -299.))
            .unwrap()
            .weight
            .iter()
            .all(|&w| w >= 0.)
    );
}

#[test]
fn negative_flow_and_stage_survive_sparse_lookup_at_block_boundaries() {
    let mut land = Land {
        cells: vec![Cell::ground(SEA); CELLS],
        rivers: vec![],
        wind: p(0., 1.),
        frame: Frame {
            origin: p(-123., 4.),
            north: p(-0.8, 0.6),
        },
    };
    for i in [0, 1, 30, 31, 32, 63, 64, 8221, CELLS - 1] {
        land.cells[i].stage = code(0.);
        land.cells[i].velocity = [-12, 84];
    }
    let data = bytes(u64::MAX, &land, Site::default());
    let page = Page(&data);
    assert_eq!(page.frame(), land.frame);
    for i in 0..CELLS {
        let tri = Triangle::at(point(i)).unwrap();
        let expected = (land.cells[i].stage != NO_RIVER).then_some(p(-12., 84.) * 0.001);
        assert_eq!(page.flow(tri), expected);
    }
}

#[test]
fn navigation_cannot_reach_a_deep_lagoon_across_a_shallow_sill() {
    let mut coast = vec![true; CELLS];
    let i = node(p(0., 0.));
    for j in around(i, 8) {
        let q = point(j);
        if q.x.abs().max(q.z.abs()) == 16. {
            coast[j] = false;
        }
    }
    assert!(!river::ocean(|j| coast[j])[i]);
    coast[node(p(0., 16.))] = true;
    assert!(river::ocean(|j| coast[j])[i]);
}

#[test]
fn a_reef_in_the_arrival_sweep_disqualifies_the_original_port() {
    let survey = Survey::new(0);
    let mut ports = navigation::harbors(&survey);
    assert!(ports.tested.iter().all(|&n| n > 0));
    let ordinary = ports.ranked.len();
    let (mut land, chosen) = choices::settle(&survey, &mut ports, None).unwrap();
    assert_eq!(ports.ranked.len(), ordinary);
    assert_eq!(chosen.prospects, ordinary);
    let landing = chosen.site.landing;
    let berth = navigation::berth(landing);
    assert!(navigation::depth(&land, landing) >= navigation::DRAFT);
    for distance in [0., navigation::RUN * 0.5, navigation::RUN] {
        let i = node(berth - p(0., distance));
        let original = land.cells[i].h;
        land.cells[i].h = SEA - 0.4;
        assert!(navigation::depth(&land, landing) < navigation::DRAFT);
        land.cells[i].h = original;
    }
    assert!(navigation::depth(&land, landing) >= navigation::DRAFT);
}

#[test]
#[ignore = "extended coast survey with a second search under closure"]
fn intermediate_bearings_preserve_the_island_and_respect_a_closed_quay() {
    let seed = 59;
    let survey = Survey::new(seed);
    let natural = bytes(seed, &survey.land, Site::default());
    let mut ports = navigation::harbors(&survey);
    let ordinary = ports.ranked.len();
    let (land, plan) = choices::settle(&survey, &mut ports, None).unwrap();
    assert_eq!(ports.primary().len(), ordinary);
    assert!(plan.rank > ordinary);
    assert_eq!(plan.prospects, ports.ranked.len());
    assert_eq!(plan.rank, plan.rejected.iter().sum::<usize>() + 1);
    let selected = ports.ranked[plan.rank - 1];
    assert_eq!(selected.catchment, plan.port.catchment);
    let landing = plan.port.geographic();
    assert!(selected.geographic().dist(landing) < 0.001);
    let page = bytes(seed, &land, plan.site);
    verify::certify(seed, &land, &plan, Page(&page));
    let soundings = ports.tested;
    let closed = choices::settle(&survey, &mut ports, Some(landing));
    assert_eq!(ports.tested, soundings);
    assert_eq!(ports.ranked.len(), plan.prospects);
    match closed {
        Ok((land, other)) => {
            assert!(other.port.geographic().dist(landing) >= 12.);
            assert_eq!(other.rank, other.rejected.iter().sum::<usize>() + 1);
            let page = bytes(seed, &land, other.site);
            verify::certify(seed, &land, &other, Page(&page));
        }
        Err(counts) => assert_eq!(counts.iter().sum::<usize>(), plan.prospects),
    }
    assert_eq!(natural, bytes(seed, &survey.land, Site::default()));
}

#[test]
fn exact_keys_have_independent_geography_including_high_bits() {
    let mut samples = vec![];
    for seed in [0, 1, 32, 33, 1 << 63, u64::MAX] {
        let mut rock = geology::erode(seed);
        let land = river::drain(seed, &mut rock);
        let data = bytes(seed, &land, Site::default());
        assert_eq!(&data[..8], &seed.to_le_bytes());
        let ground: Vec<_> = land.cells.iter().map(|c| c.h > SEA).collect();
        for old in &samples {
            assert_ne!(old, &ground);
        }
        samples.push(ground);
    }
}

#[test]
fn a_closed_landing_and_a_lost_spring_change_choices_without_moving_rock() {
    let seed = 0;
    let survey = Survey::new(seed);
    let natural = bytes(seed, &survey.land, Site::default());
    let mut ports = navigation::harbors(&survey);
    let (land, base) = choices::settle(&survey, &mut ports, None).unwrap();
    let before = bytes(seed, &land, base.site);
    verify::certify(seed, &land, &base, Page(&before));
    let (_, closed) = choices::settle(&survey, &mut ports, Some(base.port.geographic())).unwrap();
    assert!(base.port.geographic().dist(closed.port.geographic()) >= 12.);
    assert_ne!(
        base.port.frame.geographic(base.site.market),
        closed.port.frame.geographic(closed.site.market)
    );
    assert_eq!(natural, bytes(seed, &survey.land, Site::default()));
    let reduced = survey.reduce_flow(base.port.catchment);
    let mut reranked = navigation::harbors(&reduced);
    let (_, changed) = choices::settle(&reduced, &mut reranked, None).unwrap();
    assert_ne!(base.port.catchment, changed.port.catchment);
    assert_ne!(
        base.port.frame.geographic(base.site.wheel),
        changed.port.frame.geographic(changed.site.wheel)
    );
    let mut differences = 0;
    for (a, b) in survey.land.cells.iter().zip(&reduced.land.cells) {
        assert_eq!(a.h, b.h);
        assert_eq!(a.soil, b.soil);
        if a.velocity != b.velocity {
            differences += 1;
            assert_ne!(a.stage, NO_RIVER);
        }
    }
    assert!(differences > 0 && differences < CELLS / 10);
    let replay = Survey::new(seed);
    let mut ports = navigation::harbors(&replay);
    let (land, original) = choices::settle(&replay, &mut ports, None).unwrap();
    assert_eq!(before, bytes(seed, &land, original.site));
}
