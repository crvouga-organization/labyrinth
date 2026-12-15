//! Sound sources tied to the mooring, the moving hull and the one cargo body.
//! Derive velocity in metres per second. Never use route or camera progress.
use super::{
    Ears, Stereo,
    synth::{Hit, Pan, droplets, wave},
};
use wire::{
    HZ, View,
    harbor::{self, Grip},
    inlet, p, region,
};

#[derive(Default)]
pub(super) struct Inlet {
    wash: [Pan; 2],
    channel: Pan,
    wake: Pan,
    bell: Hit,
    wood: Hit,
    wood_at: wire::P,
    chain: Hit,
    cargo: Hit,
    lock: Hit,
    speed: f32,
}

// A compact kernel over a fixed world grid keeps the source on moving water.
// The bridge carries feet on its slab but leaves the channel audible below.
fn channel(ears: &Ears) -> Stereo {
    let seed = ears.map.seed;
    let q = ears.pos;
    const RANGE: f32 = 7.;
    if q.z > inlet::NORTH + RANGE
        || q.z < inlet::SOUTH - RANGE
        || q.x > inlet::EAST + RANGE
        || q.x < inlet::WEST - RANGE
    {
        return Stereo::default();
    }
    let base = p((q.x * 0.5).round(), (q.z * 0.5).round()) * 2.;
    let mut sum = 0.;
    let mut centre = p(0., 0.);
    for i in -3..=3 {
        for j in -3..=3 {
            let at = base + p(i as f32, j as f32) * 2.;
            let d = at - q;
            let kernel = 1. - d.dot(d) / (RANGE * RANGE);
            if kernel <= 0. {
                continue;
            }
            let Some(surface) = inlet::water(seed, at) else {
                continue;
            };
            let depth = surface - region::height(seed, at.x, at.z);
            if depth <= 0. {
                continue;
            }
            let Some(flow) = inlet::flow(seed, at) else {
                continue;
            };
            let power = kernel * kernel * depth.min(1.) * flow.dot(flow);
            centre = centre + d * power;
            sum += power;
        }
    }
    if sum < 0.001 {
        return Stereo::default();
    }
    let Stereo(l, r) = ears.at(q + centre * (1. / sum), 5.);
    let wet = (sum / (sum + 4.)).sqrt();
    Stereo(l * wet, r * wet)
}

impl Inlet {
    pub fn observe(&mut self, ears: &Ears, v: &View, old: &View) {
        let seed = ears.map.seed;
        let origin = v.crossing.boat(seed);
        let last = old.crossing.boat(seed);
        let dt = v.tick.saturating_sub(old.tick);
        let speed = origin.dist(last) * HZ as f32 / dt.max(1) as f32;
        self.speed = speed.min(7.);
        self.wake.target = ears.at(origin + p(0., 3.2), 7.);
        self.channel.target = channel(ears);
        let pier = harbor::pier(seed);
        for (pan, side) in self.wash.iter_mut().zip([-1., 1.]) {
            let pile = pier.center + p(side * pier.half.x, -pier.half.z * 0.5);
            pan.target = ears.at(pile, 17.);
        }
        if dt > 0 && dt <= HZ as u64 {
            if old.crossing.moving() && !v.crossing.moving() {
                let end = if v.crossing.ship() { -1. } else { 1. };
                self.wood_at = origin + p(0., end * harbor::HALF.z);
                self.wood.strike();
            }
            if (old.crossing.lid == 0 && v.crossing.lid > 0)
                || (v.crossing.open() && !old.crossing.open())
            {
                self.wood_at = ears.map.prize;
                self.wood.strike();
            }
            // A navigation bell rings for everyone, even when the road is empty.
            // Its open-air carry is much longer than voices inside a house.
            if v.clock / (HZ * 16) != old.clock / (HZ * 16) {
                self.bell.strike();
            }
            if v.cargo.grip != old.cargo.grip {
                match v.cargo.grip {
                    Grip::Player(_) | Grip::Resident(_) => self.cargo.strike(),
                    Grip::Secured => self.lock.strike(),
                    Grip::Stowing(_) | Grip::Free => self.chain.strike(),
                }
            }
            if matches!(v.cargo.grip, Grip::Free) && old.cargo.item.moving && !v.cargo.item.moving {
                self.wood_at = v.cargo.item.pos;
                self.wood.strike();
            }
        }
        if self.bell.active() {
            let direction = harbor::beacon(seed) - ears.pos;
            let distance = direction.len();
            let fade = ((105. - distance) / 28.).clamp(0., 1.);
            let gain = 0.76 * fade / (1. + (distance / 61.).powi(2));
            self.bell.pan.target =
                Stereo::pan(gain, 0.85 * direction.dot(ears.right) / distance.max(1.));
        }
        let cargo = ears.at(v.cargo.item.pos, 5.);
        self.wood.pan.target = ears.at(self.wood_at, 7.);
        self.chain.pan.target = cargo;
        self.cargo.pan.target = cargo;
        self.lock.pan.target = ears.at(harbor::cradle(seed, v.tick), 18.);
    }

    pub fn play(&mut self, out: &mut Stereo, time: f32, low: f32, foam: f32, grit: f32) {
        if self.channel.audible() {
            let swell = 0.80 + 0.13 * wave(time * 0.81) + 0.07 * wave(time * 1.27);
            self.channel.mix(
                out,
                swell
                    * (0.19 * low
                        + 0.051 * foam
                        + 0.067 * droplets(time, 21., 590.)
                        + 0.040 * droplets(time, 11., 285.)),
            );
        }
        if self.wash.iter().any(Pan::audible) {
            for (i, pan) in self.wash.iter_mut().enumerate() {
                let t = time + i as f32 * 1.75;
                let surge = 0.5 + 0.32 * wave(t * 0.177) + 0.18 * wave(t * 0.317);
                let hiss = surge * surge;
                let sand = if i == 0 { grit } else { foam };
                pan.mix(
                    out,
                    (0.085 + 0.16 * surge) * low
                        + 0.041 * hiss * sand
                        + 0.013 * hiss * droplets(t, 11. + i as f32 * 2., 470.),
                );
            }
        }
        let wake = 0.16 * self.speed;
        let roll = 0.5 + 0.5 * wave(0.29 * time + 0.12 * wave(0.83 * time));
        let strain = wave(time * 133. + 1.61 * wave(1.4 * time) + 0.11 * wave(time * 20.));
        self.wake.mix(
            out,
            wake * (0.23 * low + 0.061 * foam + 0.023 * grit)
                + (0.007 + 0.014 * wake) * strain * roll.powi(9),
        );
        self.wood.play(out, 0.72, |t| {
            (0.095 * wave(75. * t) + 0.078 * wave(144.5 * t)) * (-12. * t).exp()
                + (0.37 * grit + 0.07 * wave(310. * t)) * (-57. * t).exp()
        });
        self.bell.play(out, 5.5, |t| {
            let g = (-0.98 * t).exp();
            let bronze = 0.079 * (wave(t * 293.66) + wave(t * 294.28)) + 0.048 * wave(t * 146.83);
            bronze * g
                + (0.067 * wave(t * 440.8) + 0.048 * wave(t * 589.)) * g * g
                + 0.051 * wave(t * 1250.) * (-5.1 * t).exp()
        });
        self.chain.play(out, 0.76, |t| {
            let link = |s: f32, f: f32| (0.059 * wave(f * s) + 0.037 * grit) * (-29. * s).exp();
            link(t, 742.) + link((t - 0.087).max(0.), 922.) * (t * 11.5).min(1.)
        });
        self.cargo.play(out, 1.14, |t| {
            let ring = 0.063 * wave(587.33 * t) + 0.036 * wave(881. * t) + 0.022 * wave(1750. * t);
            ring * (-3. * t).exp() + 0.056 * low * (-20. * t).exp()
        });
        self.lock.play(out, 2., |t| {
            let catch = (t - 0.126).max(0.);
            let chime = (t - 0.28).max(0.);
            (0.21 * wave(118. * t) + 0.34 * grit) * (-30. * t).exp()
                + 0.111 * wave(catch * 334.) * (-24. * catch).exp()
                + (0.071 * wave(587.33 * chime) + 0.049 * wave(880. * chime)) * (-2.7 * chime).exp()
        });
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_crossing_carries_dry_boots_over_audible_running_water() {
        use crate::sound::Surface;
        for &seed in wire::worlds::installed() {
            let map = wire::Layout {
                seed,
                ..Default::default()
            };
            let site = inlet::site(seed);
            let mut ears = Ears {
                map: &map,
                pos: site.bridge,
                right: p(1., 0.),
                gate: 0.,
                doors: Default::default(),
                wickets: Default::default(),
                lock: Default::default(),
            };
            let Stereo(l, r) = channel(&ears);
            assert!(l + r > 0.05, "inaudible channel at bridge {seed}");
            assert!(
                wire::port::floor(seed, site.bridge) > inlet::water(seed, site.bridge).unwrap()
            );
            assert!(Surface::at(&map, site.bridge) == Surface::Planks);
            ears.pos = wire::valley::gates(seed)[0].center;
            let Stereo(l, r) = channel(&ears);
            assert_eq!((l, r), (0., 0.));
        }
    }
}
