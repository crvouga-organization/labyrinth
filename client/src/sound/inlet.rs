//! Sound sources tied to the mooring, the moving hull and the one cargo body.
//! Derive velocity in metres per second. Never use route or camera progress.
use super::{Ears, Stereo, synth::{Hit, Pan, droplets, wave}};
use wire::{HZ, View, harbor::{self, Grip}, p};

#[derive(Default)]
pub(super) struct Inlet {
    wash: [Pan; 2],
    wake: Pan,
    bell: Hit,
    wood: Hit,
    wood_at: wire::P,
    chain: Hit,
    cargo: Hit,
    lock: Hit,
    speed: f32,
}

impl Inlet {
    pub fn observe(&mut self, ears: &Ears, v: &View, old: &View) {
        let origin = harbor::boat(v.tick);
        let last = harbor::boat(old.tick);
        let dt = v.tick.saturating_sub(old.tick);
        let speed = origin.dist(last) * HZ as f32 / dt.max(1) as f32;
        self.speed = speed.min(7.);
        self.wake.target = ears.at(origin + p(0., 3.2), 7.);
        for (pan, side) in self.wash.iter_mut().zip([-1., 1.]) {
            pan.target = ears.at(harbor::PIER.center + p(side * 9.4, 2.), 17.);
        }
        if dt > 0 && dt <= HZ as u64 {
            if old.tick < harbor::ARRIVAL && v.tick >= harbor::ARRIVAL {
                self.wood_at = origin + p(0., harbor::HALF.z);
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
            let direction = harbor::BEACON - ears.pos;
            let distance = direction.len();
            let fade = ((105. - distance) / 28.).clamp(0., 1.);
            let gain = 0.76 * fade / (1. + (distance / 61.).powi(2));
            self.bell.pan.target = Stereo::pan(gain,
                0.85 * direction.dot(ears.right) / distance.max(1.));
        }
        let cargo = ears.at(v.cargo.item.pos, 5.);
        self.wood.pan.target = ears.at(self.wood_at, 7.);
        self.chain.pan.target = cargo;
        self.cargo.pan.target = cargo;
        self.lock.pan.target = ears.at(harbor::cradle(v.tick), 18.);
    }

    pub fn play(&mut self, out: &mut Stereo, time: f32, low: f32, foam: f32, grit: f32) {
        if self.wash.iter().any(|p| p.target.0 + p.target.1 > 0.) {
            for (i, pan) in self.wash.iter_mut().enumerate() {
                let t = time + i as f32 * 1.75;
                let surge = 0.5 + 0.32 * wave(t * 0.177) + 0.18 * wave(t * 0.317);
                let hiss = surge * surge;
                let sand = if i == 0 { grit } else { foam };
                pan.mix(out, (0.085 + 0.16 * surge) * low + 0.041 * hiss * sand
                    + 0.013 * hiss * droplets(t, 11. + i as f32 * 2., 470.));
            }
        }
        let wake = 0.16 * self.speed;
        let roll = 0.5 + 0.5 * wave(0.29 * time + 0.12 * wave(0.83 * time));
        let strain = wave(time * 133. + 1.61 * wave(1.4 * time) + 0.11 * wave(time * 20.));
        self.wake.mix(out, wake * (0.23 * low + 0.061 * foam + 0.023 * grit)
            + (0.007 + 0.014 * wake) * strain * roll.powi(9));
        self.wood.play(out, 0.72, |t| {
            (0.095 * wave(75. * t) + 0.078 * wave(144.5 * t)) * (-12. * t).exp()
                + (0.37 * grit + 0.07 * wave(310. * t)) * (-57. * t).exp()
        });
        self.bell.play(out, 5.5, |t| {
            let g = (-0.98 * t).exp();
            let bronze = 0.079 * (wave(t * 293.66) + wave(t * 294.28))
                + 0.048 * wave(t * 146.83);
            bronze * g + (0.067 * wave(t * 440.8) + 0.048 * wave(t * 589.)) * g * g
                + 0.051 * wave(t * 1250.) * (-5.1 * t).exp()
        });
        self.chain.play(out, 0.76, |t| {
            let link = |s: f32, f: f32| (0.059 * wave(f*s) + 0.037 * grit) * (-29. * s).exp();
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
