//! Diffuse air, leaf friction and drops use the local canopy and the
//! same pressure front as the sky. No extra noise clock or timed calls.
use super::{Stereo, Surroundings, synth::Pan};
use wire::{HZ, P, biome, haven, weather::Conditions};

#[derive(Default)]
pub(super) struct Air {
    leaves: Pan,
    shower: Pan,
    damp: f32,
    density: f32,
    taps: [f32; 2],
}

impl Air {
    pub(super) fn observe(
        &mut self,
        seed: u64,
        pos: P,
        tick: u64,
        here: Surroundings,
        sky: Conditions,
    ) -> Stereo {
        let site = haven::site(seed);
        let crown = site.forest(pos);
        let crop = site.field(pos);
        let yards = (here.village / 9.).clamp(0., 1.);
        let shelter = yards.max(0.71 * crown).max(if crop { 0.32 } else { 0. });
        let outside = (here.wall / 14.).min(1.);
        // Match the travelling wave of wind.wgsl. The weather front
        // supplies the slower swell underneath the passing gust.
        let gust = wire::gust(pos, tick as f32 / HZ as f32);
        let field = 0.72 + (1.4 + 0.29 * gust) * (1. - shelter);
        let wind = (0.36 + outside * (field - 0.36)) * (0.62 + 0.78 * sky.wind);

        // Broad, humid leaves give a softer, heavier flap than grain.
        // The grove and field masks describe stands, not individual tips.
        let broad = if crown > 0. {
            biome::jungle_at(seed, pos)
        } else {
            0.
        };
        self.damp = (0.52 * sky.humidity + 0.65 * broad + 0.34 * sky.rain).min(1.);
        let foliage = crown * (1. + broad) + if crop { 0.42 } else { 0. };
        let flex = (0.67 + 0.33 * gust) * sky.wind;
        self.leaves.target = Stereo::pan(outside * flex * foliage, 0.);
        // Walls attenuate the shower. Under trees, fewer direct drops
        // reach the ear and larger beads strike nearby leaves.
        self.density = sky.rain * (0.4 + 0.6 * crown);
        let direct = outside * (1. - 0.39 * yards) * (1. - 0.27 * crown);
        self.shower.target = Stereo::pan(direct * sky.rain.sqrt(), 0.);
        Stereo::pan(wind, 0.)
    }

    pub(super) fn play(&mut self, out: &mut Stereo, noise: [f32; 2], low: f32, l: f32, r: f32) {
        if self.leaves.audible() {
            let bright = 0.087 * (1. - 0.76 * self.damp);
            let broad = 0.19 * self.damp * low;
            self.leaves
                .stereo(out, Stereo(broad + bright * l, broad + bright * r));
        }
        if self.shower.audible() {
            // Reuse the mixer's two independent noise streams. The upper
            // tail excites brief, scattered impacts through the steady hiss.
            for (tap, n) in self.taps.iter_mut().zip(noise) {
                let drop = (self.density - 384. * (1. - n)).max(0.);
                *tap = (*tap * 0.984).max(drop);
            }
            let [a, b] = self.taps;
            self.shower
                .stereo(out, Stereo((0.066 + 0.23 * a) * l, (0.066 + 0.23 * b) * r));
        } else {
            self.taps = [0.; 2];
        }
    }
}

#[test]
fn a_shower_changes_the_leaves_but_keeps_the_same_gust_and_noise_clock() {
    use crate::sound::{Layout, View, synth::Synth};
    let map = Layout::default();
    let site = haven::site(map.seed);
    let mut sky = wire::weather::at(map.seed, &View::default());
    sky.rain = 0.;
    let listen = |pos, sky| {
        let mut s = Synth::new(map.seed);
        let here = Surroundings::at(&map, pos);
        let wind = s.air.observe(map.seed, pos, 0, here, sky);
        let leaves = s.air.leaves.target.0;
        let block = s.render();
        s.air = Air::default();
        s.wind.target = wind;
        (wind.0, leaves, block, s.render())
    };
    let (gust, leaves, dry, after) = listen(site.forest, sky);
    let (same, crown, wet, later) = listen(site.forest, Conditions { rain: 1., ..sky });
    assert!(leaves > 0.);
    assert_eq!(listen(site.plain, sky).1, 0.);
    assert_eq!((gust, leaves), (same, crown));
    assert_ne!(dry, wet);
    assert_eq!(after, later);
}
