//! A small dictionary of tuft shapes. Reuse the same leaves and positions at
//! both walking distances. Only neighbours and fine tips leave the mesh.
use crate::atlas::*;
use lab_paint::{Dice, tint};
use std::f32::consts::TAU;
use wire::{p, region::STEP, stream};

pub const VARIANTS: usize = 16;
const HABITATS: usize = FORMS / VARIANTS;

/// The forest floor and road margin have different litter, height and aspect.
pub enum Habitat {
    Shingle,
    Verge,
    Straw,
    Heath,
    Hay,
    Reed,
    Shade,
    Stream,
}

pub fn forms(source: u64) -> Vec<Stamp> {
    let mut result = Vec::new();
    for i in 0..FORMS {
        let habitat = i / VARIANTS;
        let mut d = Dice(stream(source, i as u64));
        // Length, habitual lean, stem and growing tip in linear metres and RGB.
        let (height, lean, stem, tip) = [
            (0.32, 0.19, 0xb69269, 0xdfc28d),
            (0.38, 0.45, 0xb0a64c, 0xe5bb68),
            (0.53, 0.72, 0xac903c, 0xe6bf6c),
            (0.69, 0.46, 0x93a74d, 0xdacf73),
            (0.91, 0.32, 0x739944, 0xc5c957),
            (1.00, 0.23, 0x447948, 0x99c963),
            (0.56, 0.19, 0x366548, 0x71924d),
            (0.74, 0.57, 0x587345, 0xa49e4f),
        ][habitat];
        // Stratify at sub-metre scale. Pick the most separated pair for the
        // middle distance before shuffling the rest to preserve fine detail.
        let mut offsets: [_; TUFTS] = std::array::from_fn(|k| {
            p(
                (k % 3) as f32 + d.between(0.07, 0.93),
                (k / 3) as f32 + d.between(0.07, 0.93),
            ) * (STEP / 3.)
        });
        for j in (1..TUFTS).rev() {
            offsets.swap(j, (d.r() * (j + 1) as f32) as usize);
        }
        let distance = |k: usize| {
            let v = offsets[k] - offsets[0];
            v.dot(v)
        };
        let far = (1..TUFTS)
            .max_by(|&a, &b| distance(a).total_cmp(&distance(b)))
            .unwrap();
        offsets.swap(EXPOSED - 1, far);

        let mut tufts = std::array::from_fn(|k| {
            let phase = d.r() * TAU;
            let blades = std::array::from_fn(|j| {
                let (s, c) = (phase + j as f32 * 2.4 + d.between(-0.36, 0.36)).sin_cos();
                Blade {
                    radial: p(c, s),
                    distance: d.between(0.018, 0.16),
                    width: d.between(0.024, 0.068),
                    scale: [0.92, 0.69, 0.39, 1.15][j] * d.between(0.72, 1.22),
                }
            });
            Tuft {
                origin: offsets[k],
                lean: p(lean + d.between(-0.12, 0.12), d.between(-0.23, 0.23)),
                length: height * d.between(0.35, 0.74),
                green: tint(stem, d.between(0.88, 1.12)),
                tip: tint(tip, d.between(0.88, 1.12)),
                detail: if habitat == Habitat::Shingle as usize
                    || (habitat == Habitat::Verge as usize && k >= EXPOSED && d.r() < 0.4)
                {
                    Detail::Gravel
                } else {
                    Detail::Plain
                },
                blades,
            }
        });
        if (Habitat::Heath as usize..=Habitat::Reed as usize).contains(&habitat) && d.r() < 0.58 {
            let index = EXPOSED + (d.r() * (TUFTS - EXPOSED) as f32) as usize;
            tufts[index].detail =
                Detail::Blossom(d.pick(&[0xffe1a4, 0xfbac2e, 0xffcf50, 0xf7e6b8]));
        }
        assert!(valid(&tufts));
        result.push(tufts);
    }
    assert_eq!(HABITATS, Habitat::Stream as usize + 1);
    result
}
