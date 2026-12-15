use super::*;

// Bound the fraction of contrast carried by any single, unbroken rhythm
// of 4–17 courses per tile. Folded strata can have a local direction.
// Across the full width only built masonry should read in regular bands.
fn check_rock_bands(full: &[Pixel]) {
    let rows = full
        .chunks_exact(N)
        .map(|row| row.iter().copied().map(luminance).sum::<f32>() / N as f32 - 1.);
    let mut worst = 0.0_f32;
    for count in 4..=17 {
        let phase_step = std::f32::consts::TAU * count as f32 / N as f32;
        let mut wave = Vec2::ZERO;
        for (i, row) in rows.clone().enumerate() {
            wave += Vec2::from_angle(i as f32 * phase_step) * row;
        }
        worst = worst.max(wave.length_squared());
    }
    let fraction = 2. * worst / (N as f32 * contrast(full)).powi(2);
    eprintln!("strongest regular bedrock band contains {fraction:.4} of luminance variance");
    assert!(fraction < 0.04, "regular horizontal bands across the rock");
}

#[test]
fn continuous_materials_and_strokes_meet_across_both_seams() {
    for layer in LAYERS {
        let b = Brush(1649).fork(layer as u64);
        for y in 0..23 {
            for x in 0..23 {
                let p = vec2((11 * x) as f32, (13 * y) as f32) / 256.;
                let colour = layer.ground(b, p);
                for shift in [Vec2::X, -Vec2::Y, Vec2::ONE] {
                    let delta = (colour - layer.ground(b, p + shift)).abs().max_element();
                    assert!(delta < 0.002, "{layer:?} {p} {shift} {delta}");
                }
            }
        }
    }
    let stamp = |center| {
        let mut t = Tile(vec![Vec4::ZERO; N * N]);
        t.stroke(center, vec2(8., 6.), 3., Vec4::ONE, 1.);
        t.0
    };
    let seam = stamp(Vec2::ZERO);
    assert_eq!(seam, stamp(vec2(N as f32, -(N as f32))));
    for i in [0, N - 1, N * (N - 1), N * N - 1] {
        assert!(seam[i].x > 0.);
    }
}

#[test]
fn runoff_requires_an_open_source() {
    let rain = |uptake| {
        let mut tile = Tile(vec![vec4(1., 1., 1., uptake); N * N]);
        stone::runoff(&mut tile, Brush(11), 41);
        tile.0
    };
    let sealed = rain(0.09);
    let open = rain(0.93);
    assert!(sealed.iter().all(|p| p.x == 1.));
    assert!(open.iter().filter(|p| p.x < 0.91).count() > 200);
    assert!(open.iter().any(|p| p.x > 1.03));
    assert_eq!(rain(0.93), open);

    // Open just the first capillary. A run can wrap through the bottom of
    // the tile. Measure down from the source on the torus in texels.
    let p = Brush(11).fork(103).point();
    let mut one = Tile(sealed);
    one.0[p.x as usize + N * p.y as usize].w = 0.93;
    stone::runoff(&mut one, Brush(11), 1);
    let mut below = 0;
    for (i, mark) in one.0.iter().enumerate() {
        if (mark.x - 1.).abs() > 0.02 {
            let down = (p.y - (i / N) as f32 - 0.5 + 4.).rem_euclid(N as f32) - 4.;
            assert!(down < 84., "deposit appeared above the porous joint");
            below += usize::from(down >= 2.);
        }
    }
    assert!(below > 3);
}

#[test]
fn linear_mips_do_not_drop_the_last_row_or_accumulate_rounded_means() {
    let mut pixels = vec![[0, 1, 127, 254]; N * N];
    for row in pixels.chunks_exact_mut(N).skip(4 * N / 5) {
        row.fill([255, 1, 127, 254]);
    }
    assert_eq!(mip(&pixels, 2)[3], [102, 1, 127, 254]);
    assert_eq!(mip(&pixels, 1)[0], [51, 1, 127, 254]);
}

#[test]
fn ordinary_and_unseen_banks_keep_their_scale_and_palette() {
    for seed in [1649, 1977846402, 3149851538] {
        eprintln!("seed {seed}");
        let bank = bake(seed);
        let end = bank.len() - 32;
        assert_eq!(bank.len(), 3_822_880);
        assert_eq!(&bank[..8], b"MILLm101");
        assert_eq!(&bank[end..], blake3::hash(&bank[..end]).as_bytes());
        let mut at = 8;
        for layer in LAYERS {
            let (full, _) = bank[at..at + 4 * N * N].as_chunks::<4>();
            if layer == Bedrock {
                check_rock_bands(full);
            }
            if layer == Timber {
                let (along, _) = edge_costs(full, true);
                let (across, _) = edge_costs(full, false);
                assert!(across > along * 1.4, "long fibres lost their direction");
            }
            let mut last = f32::MAX;
            for side in SIDES {
                let next = at + side * side * 4;
                let (level, _) = bank[at..next].as_chunks::<4>();
                let rms = contrast(level);
                assert!(rms <= last + 0.006, "{layer:?} detail grew at {side}");
                last = rms;
                at = next;
            }
            assert!(last < 0.012, "{layer:?} shifted the distant colour");
        }
        assert_eq!(at, end);
        super::proof::check_spans(&bank[..end]);
    }
}
