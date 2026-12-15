//! Fast geometry checks only. Exercise the reader, world fit and exact
//! triangulation without loading Bevy or a production town / authority.
#[path = "../../src/hamlet/kit.rs"]
mod reader;
use super::{RELEASE, bake};
use reader::*;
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
        [writer::TRIANGLE, writer::FRONT, writer::BASE],
        [TRIANGLE, FRONT, BASE]
    );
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
    for seed in (0..32).chain([RELEASE, 404801890966149, 375096214037096]) {
        let data = bake(seed);
        bytes.push(data.len());
        let stock = Kit::read(body(&data)).unwrap();
        for trade in TRADES {
            for style in 0..STYLES {
                let mut count = 0;
                for f in stock.faces(trade, style) {
                    count += f.len() - 2;
                    materials |= 1u32 << (f.control & MATERIAL);
                }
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
    let fit = Fit::survey(&lot, access, ground);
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
                                    if f.control & 0xc0 == BASE && y < fit.sill - 1.93 {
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
fn one_eroded_cell_changes_the_foot_without_moving_the_approach() {
    let flat = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |_| 0.);
    let gully = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |a| {
        if a.x == 3. && a.z == -0.5 { -4.0 } else { 0. }
    });
    assert_eq!(flat.sill, gully.sill);
    assert_eq!(flat.height, gully.height);
    let bottom = [RADIUS, FOOT, 0.];
    assert!((gully.point(bottom, BASE)[1] + 4.12).abs() < 1e-5);
    assert!(flat.point(bottom, BASE)[1] > gully.point(bottom, BASE)[1] + 2.);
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
    for frame in [FRONT, RETURNS[1], RETURNS[2], BASE, 0] {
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
fn traffic_changes_work_bays_without_rebuilding_the_bank() {
    let fit = example(p(0., 1.), p(2.6, 2.6), 0., 3.6, |_| 0.);
    let mut changes = 0;
    for seed in 0..32 {
        let quiet = select(&fit, Site::Ordinary, seed, -1., |_| 0.);
        let market = select(&fit, Site::Ordinary, seed, -1., |_| 1.);
        assert_eq!(quiet.1, market.1);
        if quiet.0 != market.0 {
            assert_eq!(market.0, Trade::Fish);
            changes += 1;
        }
        assert_eq!(select(&fit, Site::Inn, seed, -1., |_| 0.).0, Trade::Inn);
        assert_eq!(select(&fit, Site::Mill, seed, -1., |_| 1.).0, Trade::Mill);
    }
    assert!((1..32).contains(&changes));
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
