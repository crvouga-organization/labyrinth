//! Fast geometry checks only. Exercise the reader, world fit and exact
//! triangulation without loading Bevy or running the authority.
#[path = "../../geometry/src/house.rs"]
mod reader;
#[path = "survey.rs"]
mod survey;
use super::{RELEASE, bake};
use reader::*;
use survey::{Site, address, select};
use wire::{Block, P, p};

fn body(bytes: &[u8]) -> &[u8] {
    &bytes[8..bytes.len() - 32]
}

#[test]
fn writer_and_reader_agree_on_metres_flags_and_slots() {
    use super::kit as writer;
    assert_eq!(writer::MAGIC, MAGIC);
    assert_eq!(writer::BYTE_LIMIT, BYTE_LIMIT);
    assert_eq!(writer::TRIANGLE_LIMIT, TRIANGLE_LIMIT);
    assert_eq!(writer::DISTANT_LIMIT, DISTANT_LIMIT);
    assert_eq!(
        [
            writer::RADIUS,
            writer::PLATE,
            writer::FOOT,
            writer::JAMB,
            writer::TIE
        ],
        [RADIUS, PLATE, FOOT, JAMB, TIE]
    );
    assert_eq!(
        [writer::TRIANGLE, writer::FRONT, writer::ROOF, writer::WING],
        [TRIANGLE, FRONT, ROOF, WING]
    );
    assert_eq!(super::mesh::STONE, MASONRY);
    assert_eq!(writer::STYLES, STYLES);
    assert_eq!(writer::RETURNS, RETURNS);
    assert_eq!(format!("{:?}", writer::TRADES), format!("{TRADES:?}"));
}

#[test]
fn decode_rejects_bad_records_even_after_an_outer_checksum() {
    let bytes = bake(RELEASE);
    let payload = body(&bytes);
    for data in [&payload[..0], &payload[..3], &payload[..payload.len() - 1]] {
        assert!(Kit::read(data).is_err());
    }
    let mut short = payload.to_vec();
    short[..4].copy_from_slice(&u32::MAX.to_le_bytes());
    assert!(Kit::read(&short).is_err());
    let mut flags = payload.to_vec();
    flags[4] |= 0xe0;
    assert!(Kit::read(&flags).is_err());
    let mut misplaced = payload.to_vec();
    // The first face belongs to the footing and cannot use a roof frame.
    misplaced[4] |= ROOF;
    assert!(Kit::read(&misplaced).is_err());
    let mut collapsed = payload.to_vec();
    collapsed[5..5 + 3 * VERTEX].fill(0);
    assert!(Kit::read(&collapsed).is_err());
    let mut extra = payload.to_vec();
    extra.push(0);
    assert!(Kit::read(&extra).is_err());
}

#[test]
fn independent_batch() {
    let data = bake(RELEASE);
    assert_eq!(data, bake(RELEASE));
    assert_ne!(data, bake(RELEASE ^ 1));
    let mut counts = vec![];
    let mut distant = vec![];
    let mut bytes = vec![];
    let mut worst = (0, 0, Trade::Home, 0);
    let mut materials = 0;
    for seed in (0..32).chain([
        RELEASE,
        404801890966149,
        375096214037096,
        39245974366966,
        2995769289134,
    ]) {
        let data = bake(seed);
        bytes.push(data.len());
        let stock = Kit::read(body(&data)).unwrap();
        for trade in TRADES {
            for style in 0..STYLES {
                let mut count = 0;
                let mut catch = [0, 0];
                for f in stock.faces(trade, style) {
                    count += f.len() - 2;
                    let mut material = f.control & MATERIAL;
                    if material == super::mesh::CATCH {
                        assert_eq!(f.control & 0xe0, FRONT);
                        catch[f.len() - 3] += 1;
                        material = super::mesh::PLAIN;
                    }
                    materials |= 1u32 << material;
                }
                // Five nine-face fish on the board and a single quad per
                // hanging fish. Neither the curing line nor the supports go.
                let expected = match trade {
                    Trade::Fish => [5 * 9, 3],
                    Trade::Smoke => [5 * 9, 6],
                    _ => [0, 0],
                };
                assert_eq!(catch, expected);
                assert!(
                    stock
                        .distant(trade, style)
                        .all(|f| f.control & MATERIAL != super::mesh::CATCH)
                );
                counts.push(count);
                let far: usize = stock.distant(trade, style).map(|f| f.len() - 2).sum();
                assert!(far * 5 < count, "insufficient reduction {trade:?} {style}");
                distant.push(far);
                if count > worst.0 {
                    worst = (count, seed, trade, style);
                }
            }
        }
    }
    counts.sort();
    distant.sort();
    println!(
        "distant median {} peak {} tris",
        distant[distant.len() / 2],
        distant.last().unwrap()
    );
    bytes.sort();
    assert_eq!(materials, 0b1_1011_1111); // yard soil belongs to the ground mesh
    println!(
        "{} shells, median {} tris, peak {:?}, median {} bytes, peak {} bytes",
        counts.len(),
        counts[counts.len() / 2],
        worst,
        bytes[bytes.len() / 2],
        bytes.last().unwrap()
    );
}

fn example(out: P, half: P, offset: f32, height: f32, ground: impl Fn(P) -> f32) -> Fit {
    let center = p(0.375, -0.625);
    let lot = Block {
        center,
        half,
        top: height + ground(center),
    };
    let access = center
        + out * (out.x.abs() * half.x + out.z.abs() * half.z + 1.)
        + p(out.z, -out.x) * offset;
    let fit = survey::fit(&lot, access, ground);
    let [x, _, z] = fit.point([0., 0., RADIUS], FRONT);
    assert!(
        (p(x, z) + out).dist(access) < 1e-5,
        "door rotated away from {access:?}"
    );
    fit
}

#[test]
fn sloped_survey_keeps_the_door_clear_and_supports_all_four_elevations() {
    let data = bake(RELEASE);
    let bank = Kit::read(body(&data)).unwrap();
    let mut maximum = 0.;
    let mut counts = vec![];
    for out in [p(1., 0.), p(-1., 0.), p(0., 1.), p(0., -1.)] {
        for (span, depth, h) in [(1.65, 1.85, 2.92), (2.61, 2.49, 3.9), (3.6, 3.85, 5.25)] {
            for slope in [-0.44, 0.37] {
                let ground = |a: P| slope * a.x + 0.17 * a.z;
                let fit = example(out, p(span, depth), slope * 0.42, h, ground);
                for trade in TRADES {
                    for style in 0..STYLES {
                        for detail in [bank.faces(trade, style), bank.distant(trade, style)] {
                            let mut feet = [false; 4];
                            let mut count = 0;
                            for f in detail.filter_map(|f| fit.place(f)) {
                                assert!(f.area_ok(), "fold {trade:?} {style} {f:?} {fit:?}");
                                count += f.len() - 2;
                                for &[x, y, z] in &f.points[..f.len()] {
                                    let d = p(x, z) - fit.center;
                                    let u = d.dot(fit.right);
                                    let v = d.dot(fit.out);
                                    if (u - fit.offset).abs() < 0.38 && y - fit.sill < 2.03 {
                                        // The access centre 1 m out from the wall has a 0.36 m
                                        // personal radius clear of sills, hardware and stock.
                                        assert!(
                                            v - fit.depth < 0.64,
                                            "blocked approach {trade:?} {f:?}"
                                        );
                                    }
                                    if f.control & MATERIAL == MASONRY && y < fit.sill - 1.93 {
                                        assert!(
                                            y <= ground(p(x, z)) - 0.08,
                                            "floating foot {trade:?} {f:?} {fit:?}"
                                        );
                                        feet[if v.abs() > fit.depth {
                                            usize::from(v > 0.)
                                        } else {
                                            2 + usize::from(u > 0.)
                                        }] = true;
                                    }
                                }
                            }
                            assert!(feet.into_iter().all(|v| v));
                            if count > DISTANT_LIMIT {
                                counts.push(count);
                            }
                            assert!(count <= TRIANGLE_LIMIT);
                            maximum = f32::max(maximum, fit.sill - fit.foot);
                        }
                    }
                }
            }
        }
    }
    counts.sort();
    println!(
        "{} placements, median {} tris, peak {} tris, deepest support {maximum:.3} m",
        counts.len(),
        counts[counts.len() / 2],
        counts.last().unwrap()
    );
}

#[test]
fn slates_clear_the_continuous_deck_on_narrow_and_broad_lots() {
    use super::{
        CHAR,
        mesh::{SLATE, WOOD},
    };
    let data = bake(RELEASE);
    let kit = Kit::read(body(&data)).unwrap();
    let mut checked = 0;
    let mut least = f32::INFINITY;
    for (half, height) in [
        (p(1.72, 1.86), 2.67),
        (p(3.61, 2.02), 5.42),
        (p(2.14, 3.67), 3.73),
    ] {
        let fit = example(p(0., 1.), half, 0., height, |_| 0.);
        for trade in TRADES {
            for style in 0..STYLES {
                let surfaces = || {
                    kit.faces(trade, style)
                        .filter(|f| f.len() == 4 && matches!(f.control & 0xe0, ROOF | WING))
                        .filter_map(|f| fit.place(f))
                };
                let decks = surfaces()
                    .filter(|f| f.control & MATERIAL == WOOD && f.colors == [CHAR; 4])
                    .collect::<Vec<_>>();
                assert!(decks.len() >= 2);
                // Select lapped surfaces and omit the uniform, vertical drip edges.
                for slate in surfaces()
                    .filter(|f| f.control & MATERIAL == SLATE && f.colors[0] != f.colors[2])
                {
                    let [x, y, z]: Point = std::array::from_fn(|i| {
                        slate.points.iter().map(|q| q[i]).sum::<f32>() * 0.25
                    });
                    for deck in decks
                        .iter()
                        .filter(|d| d.control & 0xe0 == slate.control & 0xe0)
                    {
                        for i in 1..=2 {
                            let [a, b, c] = [deck.points[0], deck.points[i], deck.points[i + 1]];
                            let relative = |q: Point| p(q[0] - a[0], q[2] - a[2]);
                            let (ab, ac, q) = (relative(b), relative(c), relative([x, y, z]));
                            let cross = |u: P, v: P| u.x * v.z - u.z * v.x;
                            let u = cross(q, ac) / cross(ab, ac);
                            let v = cross(ab, q) / cross(ab, ac);
                            if u >= 0. && v >= 0. && u + v <= 1. {
                                let gap = y - (a[1] + u * (b[1] - a[1]) + v * (c[1] - a[1]));
                                assert!(
                                    gap > 0.005,
                                    "buried slate {trade:?} {style} {gap} {fit:?}"
                                );
                                checked += 1;
                                least = least.min(gap);
                            }
                        }
                    }
                }
            }
        }
    }
    println!("{checked} slate centres above deck, least clearance {least:.4} m");
    assert!(checked > 11000);
}

// Test a conservative swept box using the hydraulic survey. The
// wheel rotates in the YZ plane, with the bearing on the east wall.
fn paddle_gap(seed: u64, pts: &[Point]) -> f32 {
    let wheel = wire::port::current::drive(seed);
    let radius = wheel.radius + 0.08;
    for (axis, mid) in [(1, wheel.axle), (2, wheel.center.z)] {
        if pts.iter().all(|p| p[axis] < mid - radius) || pts.iter().all(|p| p[axis] > mid + radius)
        {
            return f32::INFINITY;
        }
    }
    pts.iter()
        .map(|p| wheel.center.x - wheel.half_span - p[0])
        .fold(f32::INFINITY, f32::min)
}

#[test]
fn wheel_return_keeps_the_paddle_sweep_clear() {
    let seed = wire::worlds::id(0);
    let (fit, trade, _) = address(seed, wire::terrain::MILL);
    assert_eq!(trade, Trade::Mill);
    let data = bake(RELEASE);
    let stock = Kit::read(body(&data)).unwrap();
    let mut nearest = f32::INFINITY;
    for style in 0..STYLES {
        for detail in [
            stock.faces(Trade::Mill, style),
            stock.distant(Trade::Mill, style),
        ] {
            for f in detail.filter_map(|f| fit.place(f)) {
                nearest = nearest.min(paddle_gap(seed, &f.points[..f.len()]));
            }
        }
    }
    println!("clearance behind the paddle sweep {nearest:.4} m");
    assert!(nearest.is_finite() && nearest > 0.038);
}

#[test]
fn every_town_page_keeps_the_approach_free() {
    use wire::terrain::{self, MILL};
    let data = bake(RELEASE);
    let stock = Kit::read(body(&data)).unwrap();
    let mut counts = Vec::new();
    let mut nearest = f32::INFINITY;
    let mut wheel_gap = f32::INFINITY;
    for &seed in wire::worlds::installed() {
        for i in 0..terrain::plots(seed).len() {
            let access = terrain::door(seed, i);
            let (fit, trade, style) = address(seed, i);
            let head = wire::region::height(seed, access.x, access.z) + 2.03;
            let [x, _, z] = fit.point([0., 0., RADIUS], FRONT);
            assert!((p(x, z) + fit.out).dist(access) < 0.001);
            for faces in [stock.faces(trade, style), stock.distant(trade, style)] {
                let mut count = 0;
                for f in faces.filter_map(|face| fit.place(face)) {
                    assert!(f.area_ok(), "fold at {seed}/{i}: {f:?}");
                    count += f.len() - 2;
                    let pts = &f.points[..f.len()];
                    // Test whole face bounds, including edges crossing the
                    // approach with both endpoints outside the walking radius.
                    if pts.iter().any(|p| p[1] <= head) {
                        let edge = |axis: usize, pos: f32| {
                            let lo = pts.iter().map(|p| p[axis]).fold(f32::INFINITY, f32::min);
                            let hi = pts
                                .iter()
                                .map(|p| p[axis])
                                .fold(f32::NEG_INFINITY, f32::max);
                            pos - pos.clamp(lo, hi)
                        };
                        let gap = edge(0, access.x).hypot(edge(2, access.z));
                        assert!(gap > 0.36, "approach at {seed}/{i} {gap} m: {f:?}");
                        nearest = nearest.min(gap);
                    }
                    if i == MILL {
                        wheel_gap = wheel_gap.min(paddle_gap(seed, pts));
                    }
                }
                if count > DISTANT_LIMIT {
                    counts.push(count);
                }
            }
        }
    }
    counts.sort_unstable();
    println!(
        "{} town plots, near median {} peak {}, nearest face to approach {nearest:.4} m, mill {wheel_gap:.4} m",
        counts.len(),
        counts[counts.len() / 2],
        counts.last().unwrap()
    );
    assert!(wheel_gap.is_finite() && wheel_gap > 0.038);
}

#[test]
fn one_eroded_cell_changes_the_foot_without_moving_the_approach() {
    let flat = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |_| 0.);
    let gully = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |a| {
        if a.x == 3. && a.z == -0.5 { -4.0 } else { 0. }
    });
    assert_eq!(flat.sill, gully.sill);
    assert_eq!(flat.height, gully.height);
    let bottom = [RADIUS, FOOT, 0.];
    assert!((gully.point(bottom, MASONRY)[1] + 4.12).abs() < 1e-5);
    assert!(flat.point(bottom, MASONRY)[1] > gully.point(bottom, MASONRY)[1] + 2.);
    assert_eq!(
        flat.point([0., 0., RADIUS], FRONT),
        gully.point([0., 0., RADIUS], FRONT)
    );
}

#[test]
fn one_raised_bank_lifts_only_its_openings() {
    let flat = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |_| 0.);
    let bank = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |a| {
        if a.x == 3. && a.z == -0.5 { 1.45 } else { 0. }
    });
    assert_eq!(flat.sill, bank.sill);
    assert_eq!(flat.foot, bank.foot);
    assert_eq!(flat.hand, bank.hand);
    let window = [RADIUS, 0.67, 0.];
    assert!(bank.point(window, RETURNS[0])[1] > 1.55);
    for frame in [FRONT, RETURNS[1], RETURNS[2], MASONRY, 0] {
        assert_eq!(flat.point(window, frame), bank.point(window, frame));
    }
    let mirrored = Fit { hand: -1., ..bank };
    assert_eq!(
        bank.point(window, RETURNS[0]),
        mirrored.point([-RADIUS, 0.67, 0.], RETURNS[2])
    );
    for y in [0.42, TIE, PLATE] {
        let p = [RADIUS, y, 0.];
        assert_eq!(flat.point(p, RETURNS[0]), bank.point(p, RETURNS[0]));
    }
}

#[test]
fn both_awnings_land_on_the_jambs_and_leave_the_door_free() {
    use super::{House, mesh::Mesh, quaternius};
    let house = House::design(super::Trade::Fish, 0, RELEASE);
    let x = (RADIUS + JAMB) * 0.5;
    let jamb = (RADIUS - JAMB) * 0.39 + 0.031;
    for distant in [false, true] {
        let mut mesh = Mesh {
            distant,
            ..Default::default()
        };
        let [_, rail, edge] = quaternius::awning(&mut mesh, house, x, jamb, 2.23);
        let mut feet = [false; 2];
        let mut nose = 0f32;
        for f in mesh.faces {
            for [u, y, z] in f.points {
                assert!((JAMB..=RADIUS).contains(&u));
                assert!((RADIUS..=RADIUS + 0.55).contains(&z));
                if y < rail && z < RADIUS + 0.087 {
                    for (i, post) in [x - jamb, x + jamb].into_iter().enumerate() {
                        feet[i] |= (post - u).abs() < 0.07;
                    }
                }
                nose = nose.max(z);
            }
        }
        assert!(distant || feet.into_iter().all(|present| present));
        assert!(nose > edge);
    }
}

#[test]
fn shutter_leaves_need_room_on_their_own_side() {
    use super::{House, mesh::Mesh, quaternius};
    let house = House::design(super::Trade::Fish, 0, RELEASE);
    for distant in [false, true] {
        let leaves = |span| {
            let mut mesh = Mesh {
                distant,
                ..Default::default()
            };
            quaternius::shutters(&mut mesh, house, span, 0., 0.5, [1.14, 2.038]);
            mesh.faces
        };
        let both = leaves([-2., 2.]);
        let right = leaves([-1., 2.]);
        assert!(!right.is_empty());
        assert_eq!(both.len(), 2 * right.len());
        assert!(leaves([-1., 1.]).is_empty());
        let free = both.iter().filter(|f| f.points[0][0] > 0.);
        for (a, b) in free.zip(right) {
            assert_eq!((a.points, a.colors), (b.points, b.colors));
            for [x, y, z] in b.points {
                assert!((0.5..=1.1).contains(&x));
                assert!((1.14..=2.038).contains(&y));
                let projection_mm = ((z - RADIUS) * 1000.).round() as i32;
                assert!((0..=165).contains(&projection_mm), "{projection_mm} mm");
            }
        }
    }
}

#[test]
fn damp_lower_laps_follow_the_wall_without_moving_the_roof() {
    use super::{
        House,
        mesh::{Mesh, SLATE},
        roof,
    };
    let dry = House::design(super::Trade::Fish, 0, RELEASE);
    let slates = |damp| {
        let mut mesh = Mesh::default();
        roof::build(&mut mesh, House { damp, ..dry });
        mesh.faces
            .into_iter()
            .filter(|f| f.control & MATERIAL == SLATE)
            .collect::<Vec<_>>()
    };
    let a = slates(false);
    let b = slates(true);
    assert_eq!(a.len(), b.len());
    let mut changed = 0;
    for (a, b) in a.iter().zip(&b) {
        assert_eq!(a.points, b.points);
        if a.colors != b.colors {
            changed += 1;
            assert!(a.points[0][1] < PLATE + dry.rise);
        }
    }
    assert!(changed > 100 && changed < a.len());
}

#[test]
fn traffic_changes_work_bays_without_rebuilding_the_bank() {
    let fit = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |_| 0.);
    let mut changes = 0;
    for &seed in wire::worlds::installed() {
        let quiet = select(&fit, Site::Ordinary, seed, -1., |_| 0.);
        let market = select(&fit, Site::Ordinary, seed, -1., |_| 1.);
        assert_eq!(quiet.1, market.1);
        if quiet.0 != market.0 {
            assert!(matches!(
                market.0,
                Trade::Cooper | Trade::Fish | Trade::Sail
            ));
            changes += 1;
        }
        assert_eq!(select(&fit, Site::Inn, seed, -1., |_| 0.).0, Trade::Inn);
        assert_eq!(select(&fit, Site::Mill, seed, -1., |_| 1.).0, Trade::Mill);
    }
    assert!((1..wire::worlds::COUNT).contains(&changes));
}

#[test]
fn distance_swap_preserves_the_envelope() {
    use std::f32::consts::TAU;
    let data = bake(RELEASE);
    let stock = Kit::read(body(&data)).unwrap();
    let mut errors = vec![];
    let mut worst = (0., Trade::Home, 0);
    for trade in TRADES {
        for style in 0..STYLES {
            let points = |faces: Faces| {
                faces
                    .flat_map(|f| f.points.into_iter().take(f.len()))
                    .collect::<Vec<_>>()
            };
            let a = points(stock.faces(trade, style));
            let b = points(stock.distant(trade, style));
            for step in 0..24 {
                let angle = step as f32 * TAU / 24.;
                for tilt in [0f32, 0.4, 1., 1.57] {
                    let support = |points: &[Point]| {
                        points
                            .iter()
                            .map(|&[x, y, z]| {
                                tilt.cos() * (angle.cos() * x + angle.sin() * z) + y * tilt.sin()
                            })
                            .fold(f32::NEG_INFINITY, f32::max)
                    };
                    let error = (support(&a) - support(&b)).abs();
                    if error > worst.0 {
                        worst = (error, trade, style);
                    }
                    errors.push(error);
                }
            }
        }
    }
    errors.sort_by(f32::total_cmp);
    println!(
        "{} directional extents, median {:.3} m, worst {worst:?}",
        errors.len(),
        errors[errors.len() / 2]
    );
    assert!(worst.0 < 0.13, "profile pops by {worst:?}");
}
