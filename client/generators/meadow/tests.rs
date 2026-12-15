use super::*;

#[test]
fn meadow_directory_rejects_wrong_worlds_and_resolves_each_local_palette() {
    use wire::worlds;
    let pages = worlds::installed().len();
    let directory_bytes = pages * DIRECTORY_PAGE;
    let mut body = vec![0; directory_bytes + pages * WORLD_RECORD];
    let key = (EASTING.start, NORTHING.start);
    for (i, &seed) in worlds::installed().iter().enumerate() {
        let tile = index(seed, key).unwrap();
        body[tile..tile + 2].copy_from_slice(&((i + 1) as u16).to_le_bytes());
        let header = directory_bytes + i * WORLD_RECORD;
        body[header..header + 8].copy_from_slice(&seed.to_le_bytes());
        body[header + 8..header + 12].copy_from_slice(&1u32.to_le_bytes());
        body.extend([i as u8, 0x22, 0x44, 0xff]);
    }
    body.resize(body.len() + pages * BLOCK, 0);
    let directory = Tiles::read(&body).unwrap();
    for (i, &seed) in worlds::installed().iter().enumerate() {
        let (data, palette) = directory.block(&body, seed, key).unwrap();
        assert_eq!(
            vertex(data, palette, CELLS, CELLS),
            [i as u8, 0x22, 0x44, 0xff]
        );
        assert!(directory.block(&body, seed, (key.0 + 1, key.1)).is_none());
    }
    assert!(Tiles::read(&body[..body.len() - 1]).is_err());
    for i in [0, directory_bytes, directory_bytes + 8] {
        body[i] ^= 1;
        assert!(Tiles::read(&body).is_err(), "corrupt field {i} accepted");
        body[i] ^= 1;
    }
}

#[test]
fn both_lods_share_two_well_separated_tufts_per_stamp() {
    for seed in [0, 0x6773_de71, u64::MAX] {
        let forms = stamps::forms(seed);
        assert_eq!(forms.len(), FORMS);
        for stamp in forms {
            assert!(valid(&stamp));
            let far = stamp[0].origin.dist(stamp[1].origin);
            assert!(stamp.iter().all(|t| t.origin.dist(stamp[0].origin) <= far));
            assert!(
                stamp[..EXPOSED]
                    .iter()
                    .all(|t| !matches!(t.detail, Detail::Blossom(_)))
            );
        }
    }
}

#[test]
fn loss_of_soil_and_shade_change_cover_without_moving_neighbours() {
    let soil = Soil {
        path: 3.,
        wet: 0.7,
        shade: 0.,
        scour: 0.,
    };
    let visible = |heights, shade| {
        let mut draws = Dice(93);
        let chance = pasture(Soil { shade, ..soil }, false);
        let rise = slope(heights);
        (0..64).fold(0u64, |mask, i| {
            let survives = retains(draws.r(), chance, rise[i % 2]);
            mask | (u64::from(survives) << i)
        })
    };
    let exposed = visible([2.; 4], 0.24);
    let shaded = visible([2.; 4], 0.7);
    assert!(exposed.count_ones() > shaded.count_ones() && shaded != 0);
    assert_eq!(exposed & shaded, shaded);
    assert_eq!(visible([0., 3., 0., 3.], 0.), 0);
    assert_eq!(slope([0., 2., 0., 2.]), [1., 1.]);
}

#[test]
fn wild_growth_leaves_deliveries_workings_and_active_beds_clear() {
    use wire::terrain::town;
    for &seed in wire::worlds::installed() {
        let yards = Yards::new(seed);
        let s = inlet::site(seed);
        for q in [
            s.well,
            s.wheel,
            s.market,
            s.bridge,
            s.landing,
            harbor::pier(seed).center,
        ] {
            assert!(
                !yards.room(q, 0.24),
                "public site exposed to roots at {seed} {q:?}"
            );
        }
        for i in 0..town::plots(seed).len() {
            assert!(!yards.room(town::door(seed, i), 0.24));
        }
        if let Some(history) = town::history(seed) {
            for field in &history.holdings {
                if field.tended(&history.households) {
                    assert!(!yards.room(field.center, 0.24));
                    assert!(!yards.room(field.gate, 0.24));
                }
            }
        }
    }
}

#[test]
fn a_tile_rebuilt_in_isolation_keeps_the_same_edge_and_mask() {
    let stamps = stamps::forms(0x9863_3512);
    for &seed in wire::worlds::installed() {
        let cover = Canopy::page(seed);
        // The nearest forest seam is inland and carries actual tufts.
        let wood = wire::haven::site(seed).forest;
        let x = (wood.x / region::SIZE).round() as i32;
        let z = region::key(wood).1;
        let here = block(seed, (x - 1, z), &cover, &stamps).unwrap();
        let next = block(seed, (x, z), &cover, &stamps).unwrap();
        assert_eq!(here, block(seed, (x - 1, z), &cover, &stamps).unwrap());
        let mut palette = Palette::default();
        let mut encoded = Vec::new();
        for raw in [&here, &next] {
            let start = encoded.len();
            palette.tile(raw, &mut encoded);
            let packed = &encoded[start..];
            assert_eq!(&packed[VERTICES..], &raw[RAW_VERTICES..]);
            for j in 0..=CELLS {
                for i in 0..=CELLS {
                    let k = 4 * (j * (CELLS + 1) + i);
                    assert_eq!(vertex(packed, &palette.colors, i, j), raw[k..k + 4]);
                }
            }
        }
        for row in 0..=CELLS {
            let start = row * (CELLS + 1) * 4;
            let end = start + CELLS * 4;
            assert_eq!(&here[end..end + 4], &next[start..start + 4]);
        }
        let mut blossoms = 0;
        for raw in here[RAW_VERTICES..].chunks_exact(2) {
            let code = u16::from_le_bytes([raw[0], raw[1]]);
            for (k, t) in stamps[code as usize >> TUFTS].iter().enumerate() {
                if code & (1 << k) != 0 && matches!(t.detail, Detail::Blossom(_)) {
                    blossoms += 1;
                }
            }
        }
        assert!(blossoms <= 96);
    }
}

#[test]
fn atlas_indices_are_complete_and_each_installed_coast_fits_the_release_budget() {
    use wire::worlds;
    const { assert!(WIDTH * ROWS * worlds::COUNT < u16::MAX as usize) };
    let pages = worlds::installed().len();
    assert!(WIDTH * ROWS * pages < u16::MAX as usize);
    let mut next = 0;
    let mut blocks = 0;
    for &seed in worlds::installed() {
        for z in NORTHING {
            for x in EASTING {
                assert_eq!(index(seed, (x, z)), Some(next));
                assert_eq!(worlds::id(next / (2 * WIDTH * ROWS)), seed);
                next += 2;
                // Bound storage before fitting a single tuft. Charge a full
                // tile whenever even one corner rises into the tidal band.
                let q = region::corner((x, z));
                let middle = q + p(region::SIZE * 0.5, region::SIZE * 0.5);
                let visible = region::sea_depth(seed, middle) <= 0.
                    || (0..=CELLS).any(|j| {
                        (0..=CELLS).any(|i| {
                            region::sample(seed, q.x + i as f32 * STEP, q.z + j as f32 * STEP)
                                >= TIDE
                        })
                    });
                blocks += usize::from(visible);
            }
        }
    }
    assert_eq!(next, pages * DIRECTORY_PAGE);
    let book = bincode::serialized_size(&stamps::forms(0)).unwrap() as usize;
    // Up to 65,536 full-precision colours can be fitted per island.
    let cost = 48 + book + next + blocks * BLOCK + pages * (WORLD_RECORD + 65536 * 4);
    assert!(
        cost <= LIMIT,
        "{blocks} above-tide blocks require {cost} bytes, cap {LIMIT}"
    );
    eprintln!(
        "{} installed islands require {blocks} above-tide blocks, at most {cost} bytes with full palettes",
        pages
    );
}
