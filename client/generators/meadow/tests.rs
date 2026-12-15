use super::*;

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
    let forms = stamps::forms(93);
    let q = p(34., wire::valley::grid::SOUTH - 18.);
    let soil = Soil {
        path: 3.,
        wet: 0.7,
        shade: 0.,
        scour: 0.,
    };
    let count = |heights, shade| {
        (0..64)
            .map(|e| {
                let bits = choose(7, q, heights, Soil { shade, ..soil }, &forms, e, &mut 0);
                (bits & 0x1ff).count_ones()
            })
            .sum::<u32>()
    };
    let exposed = count([2.; 4], 0.);
    let shaded = count([2.; 4], 0.7);
    assert!(exposed > shaded && shaded > 0);
    assert_eq!(count([0., 3., 0., 3.], 0.), 0);
    assert_eq!(slope([0., 2., 0., 2.]), [1., 1.]);
}

#[test]
fn a_tile_rebuilt_in_isolation_keeps_the_same_edge_and_mask() {
    let stamps = stamps::forms(0x9863_3512);
    for &seed in wire::worlds::installed() {
        let cover = Canopy::page(seed);
        let here = block(seed, (0, -8), &cover, &stamps).unwrap();
        let next = block(seed, (1, -8), &cover, &stamps).unwrap();
        assert_eq!(here, block(seed, (0, -8), &cover, &stamps).unwrap());
        for row in 0..=CELLS {
            let start = row * (CELLS + 1) * 4;
            let end = start + CELLS * 4;
            assert_eq!(&here[end..end + 4], &next[start..start + 4]);
        }
        let mut blossoms = 0;
        for raw in here[VERTICES..].chunks_exact(2) {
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
fn atlas_indices_are_complete_and_even_a_dry_island_fits() {
    use wire::worlds::{self, COUNT as PAGES};
    const { assert!(WIDTH * ROWS * PAGES < u16::MAX as usize) };
    let mut next = 0;
    for &seed in worlds::installed() {
        for z in NORTHING {
            for x in EASTING {
                assert_eq!(index(seed, (x, z)), Some(next));
                assert_eq!(worlds::id(next/(2*WIDTH*ROWS)),seed);
                next += 2;
            }
        }
    }
    assert_eq!(next, DIRECTORY);
    let book = bincode::serialized_size(&stamps::forms(0)).unwrap() as usize;
    assert!(48 + book + DIRECTORY + WIDTH * ROWS * PAGES * BLOCK <= LIMIT);
}
