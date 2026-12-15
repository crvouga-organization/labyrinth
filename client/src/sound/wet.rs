//! Response of a shoe compressing open soil. Sample the terrain on impact,
//! keeping that footprint even if the next packet crosses onto dry ground.
use super::{Surface, region, synth::droplets};
use wire::Actor;

#[derive(Default)]
pub(super) struct Contact {
    softness: f32,
    squeeze: f32,
    film: f32,
    release: f32,
}

impl Contact {
    pub fn at(seed: u64, surface: Surface, foot: Actor, distance: f32, ticks: u64) -> Self {
        let wire::P { x, z } = foot.pos;
        if !matches!(surface, Surface::Grass | Surface::Earth)
            || !foot.alive
            || !foot.moving
            || distance <= 0.
            || ticks == 0
        {
            return Self::default();
        }
        // A running player can briefly clear a crest. A bridge sits over
        // the wet channel, but does not transmit mud to a boot on its deck.
        if (foot.y - wire::port::floor(seed, foot.pos)).abs() > 0.12 {
            return Self::default();
        }
        let speed = distance * wire::HZ as f32 / ticks as f32;
        // The inlet survey spans the island. Only the fine settlement
        // uses its original soil. Elsewhere drainage has reshaped it.
        if wire::terrain::town::inside(seed, foot.pos) {
            let soil = wire::inlet::soil(seed, foot.pos);
            return Self::from_soil(surface, speed, soil.moisture, soil.flood);
        }
        if region::works(x, z) {
            return Self::default();
        }
        let Some(soil) = wire::basin::sample(seed, x, z) else {
            return Self::default();
        };
        // The pond fills after the catchment is baked. Standing water
        // wets the sole and sheds spray even on a naturally dry bed.
        let bank = wire::haven::site(seed).wet(foot.pos);
        Self::from_soil(surface, speed, soil.damp.max(bank), soil.runoff.max(bank))
    }

    fn from_soil(surface: Surface, speed: f32, damp: f32, runoff: f32) -> Self {
        // Ordinary pasture holds moisture too. Reserve the audible pull for
        // wet banks so drier shoulders keep the original crisp footfall.
        const BANK: f32 = 0.60;
        if speed <= 0. || damp <= BANK {
            return Self::default();
        }
        let pressure = (speed / 4.).clamp(0., 1.);
        let wet = (damp - BANK) / (1. - BANK);
        // A packed path pulls at the sole. Grass bends and sheds more spray.
        let (compression, spray) = match surface {
            Surface::Earth => (1., 0.78),
            Surface::Grass => (0.56, 1.),
            _ => return Self::default(),
        };
        let softness = wet * compression;
        Self {
            softness,
            squeeze: softness * pressure.sqrt(),
            film: spray * wet * pressure * runoff.sqrt(),
            release: 0.118 - pressure * 0.065,
        }
    }

    pub fn color(&self, dry: f32, t: f32, variation: f32, low: f32, foam: f32) -> f32 {
        if self.softness <= 0. {
            return dry;
        }
        // Heel pressure closes the air gaps. A shorter, less even pull as
        // the toes lift reveals tiny bubbles in the displaced water.
        let heel = (84. * t).min(1.) * (-21. * t).exp();
        let age = (t - self.release - 0.031 * variation).max(0.);
        let peel = (age * 58.).min(1.) * (-21. * age).exp();
        let mut press = 0.22 * low * self.squeeze;
        let mut lift = 0.;
        if age > 0. {
            let pull = droplets(age, 30. + 8. * variation, 385. + 124. * variation);
            lift = self.squeeze * (0.042 * foam + 0.098 * pull);
        }
        if self.film > 0. {
            press += self.film * (0.096 * foam + 0.078 * droplets(t, 32. + 5. * variation, 840.));
            if age > 0. {
                let scatter = droplets(age, 25. - 7. * variation, 816. - 210. * variation);
                lift += self.film * (0.049 * foam + 0.126 * scatter);
            }
        }
        let tail = ((0.245 - t) * 40.).clamp(0., 1.);
        dry * (1. - 0.52 * self.softness) + (press * heel + lift * peel) * tail
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn dry_and_hard_surfaces_keep_the_original_voice() {
        for contact in [
            Contact::from_soil(Surface::Earth, 4., 0.2, 1.),
            Contact::from_soil(Surface::Grass, 0., 1., 1.),
            Contact::from_soil(Surface::Planks, 4., 1., 1.),
            Contact::from_soil(Surface::Stone, 4., 1., 1.),
        ] {
            assert_eq!(contact.color(0.063, 0.09, 0.6, 0.2, 0.1), 0.063);
        }
    }

    #[test]
    fn movement_material_and_runoff_shape_individual_contacts() {
        let slow = Contact::from_soil(Surface::Earth, 1., 0.84, 0.7);
        let fast = Contact::from_soil(Surface::Earth, 4., 0.84, 0.7);
        let grass = Contact::from_soil(Surface::Grass, 4., 0.84, 0.7);
        let mud = Contact::from_soil(Surface::Earth, 4., 0.84, 0.);
        assert!(fast.release < slow.release && fast.squeeze > slow.squeeze);
        assert!(grass.squeeze < fast.squeeze && grass.film > fast.film);
        let sound = |contact: &Contact, variation| {
            std::array::from_fn::<_, 210, _>(|i| {
                contact.color(0., i as f32 * 0.001, variation, 0., 0.)
            })
        };
        let same_step = sound(&fast, 0.44);
        assert_eq!(same_step, sound(&fast, 0.44));
        assert_ne!(same_step, sound(&fast, -0.32));
        assert_ne!(same_step, sound(&mud, 0.44));
    }

    #[test]
    fn only_grounded_open_country_footprints_respond_to_soil() {
        let seed = 7;
        // Sample across the actual road. Exclude the town and pond so
        // the contact here must come from catchment moisture alone.
        let pos = wire::tracks::road(seed)
            .windows(3)
            .find_map(|span| {
                let tangent = (span[2] - span[0]).unit();
                [-8., -3., 0., 3., 8.].into_iter().find_map(|side| {
                    let q = span[1] + wire::p(tangent.z, -tangent.x) * side;
                    let s = wire::basin::sample(seed, q.x, q.z)?;
                    (s.damp > 0.75
                        && !wire::terrain::town::inside(seed, q)
                        && !region::works(q.x, q.z)
                        && wire::haven::site(seed).wet(q) == 0.)
                        .then_some(q)
                })
            })
            .expect("seed 7 has damp ground along the crossing");
        let mut foot = Actor {
            pos,
            alive: true,
            moving: true,
            y: region::height(seed, pos.x, pos.z),
            ..Default::default()
        };
        let contact = |foot: Actor, distance, ticks| {
            Contact::at(seed, Surface::Grass, foot, distance, ticks).softness
        };
        assert!(contact(foot, 0.12, 1) > 0.);
        assert_eq!(contact(foot, 0., 1), 0.);
        assert_eq!(contact(foot, 0.12, 0), 0.);
        let soil = wire::basin::sample(seed, pos.x, pos.z).unwrap();
        assert_eq!(
            contact(foot, 0.12, 1),
            Contact::from_soil(
                Surface::Grass,
                0.12 * wire::HZ as f32,
                soil.damp,
                soil.runoff
            )
            .softness
        );
        foot.moving = false;
        assert_eq!(contact(foot, 0.12, 1), 0.);
        foot.moving = true;
        foot.y += 0.32;
        assert_eq!(contact(foot, 0.12, 1), 0.);
        foot.pos = wire::p(0., 34.);
        foot.y = region::height(seed, foot.pos.x, foot.pos.z);
        assert_eq!(contact(foot, 0.12, 1), 0.);
    }

    #[test]
    fn pond_water_reaches_a_wading_boot_even_on_a_dry_catchment() {
        for &seed in wire::worlds::installed() {
            let pos = wire::haven::site(seed).pond;
            let foot = Actor {
                pos,
                alive: true,
                moving: true,
                y: region::height(seed, pos.x, pos.z),
                ..Default::default()
            };
            let wading = Contact::at(seed, Surface::Grass, foot, 0.08, 1);
            assert!(
                wading.squeeze > 0. && wading.film > 0.,
                "dry pond on {seed}"
            );
            let deck = Contact::at(seed, Surface::Planks, foot, 0.08, 1);
            assert_eq!(deck.softness, 0.);
        }
    }
}
