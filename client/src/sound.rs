//! Presentation only. The optional LAB_AUDIO file contains the same interleaved
//! 48 kHz signed little-endian stereo samples sent to the playback queue.
mod music;
mod output;
mod synth;
#[cfg(test)]
mod tests;

use std::{env, fs::File, io::Write};
use wire::{DUSK, GATE, HZ, Layout, Life, MAX, NIGHT, P, View, forward, p};

const RATE: usize = 48_000;
const FRAMES: usize = RATE / HZ as usize;
type Pcm = [u8; FRAMES * 4];

pub struct Sound {
    output: Option<output::Output>,
    capture: Option<File>,
    mixer: Mixer,
}

impl Sound {
    pub fn start() -> Self {
        let capture = env::var_os("LAB_AUDIO").and_then(|path| {
            File::create(path)
                .inspect_err(|e| eprintln!("audio capture unavailable: {e}"))
                .ok()
        });
        Self {
            output: output::Output::start(),
            capture,
            mixer: Mixer::default(),
        }
    }

    pub fn update(&mut self, map: &Layout, view: &View, listener: usize, yaw: f32) {
        if (self.output.is_none() && self.capture.is_none()) || listener >= MAX {
            return;
        }
        // Cover skipped packets, bounding catch-up work after a long stall.
        // A frozen view (e.g. a wipe) still gets a block of ambience per reply.
        let ticks = self.mixer.elapsed(view).clamp(1, HZ as u64 / 4);
        for i in 1..=ticks {
            if i == ticks {
                self.mixer.update(map, view, listener, yaw);
            }
            let pcm = self.mixer.synth.render();
            if let Some(file) = &mut self.capture
                && let Err(e) = file.write_all(&pcm)
            {
                eprintln!("audio capture stopped: {e}");
                self.capture = None;
            }
            if let Some(out) = &self.output {
                out.play(pcm);
            }
        }
    }
}

#[derive(Default)]
struct Mixer {
    previous: Option<View>,
    stride: [f32; MAX],
    hoof_stride: f32,
    synth: synth::Synth,
}

#[derive(Clone, Copy, Default, PartialEq, Eq)]
enum Surface {
    #[default]
    Earth,
    Grass,
    Stone,
    Planks,
}

impl Surface {
    fn at(map: &Layout, pos: P) -> Self {
        let P { x, z } = pos;
        let plate = pos - map.plate;
        if plate.x.abs().max(plate.z.abs()) < map.half_plate {
            return Self::Planks;
        }
        if (8. ..26.).contains(&z) {
            return Self::Stone;
        }
        // Match the winding orchard path and the spur to the scale in terrain().
        let distance = if z < 8. {
            (x - 0.32 * (z * 0.8).sin()).abs()
        } else if z < 39. {
            x.abs()
                .min((x - map.side * 2.7).abs() + ((z - 33.).abs() - 3.).max(0.))
        } else {
            x.abs()
        };
        if distance < 1.42 {
            Self::Earth
        } else {
            Self::Grass
        }
    }
}

#[derive(Clone, Copy, Default)]
struct Stereo(f32, f32);

impl Stereo {
    fn pan(level: f32, pan: f32) -> Self {
        Self(level * (1. - pan).sqrt(), level * (1. + pan).sqrt())
    }
}

struct Ears<'a> {
    map: &'a Layout,
    pos: P,
    right: P,
    gate: f32,
}

impl Ears<'_> {
    fn at(&self, source: P, radius: f32) -> Stereo {
        let offset = source - self.pos;
        let range = offset.len() / radius;
        let transmission = if self.map.clear(self.pos, source, self.gate) {
            1.
        } else {
            0.24
        };
        Stereo::pan(
            transmission / (1. + range * range),
            0.82 * offset.unit().dot(self.right),
        )
    }
}

impl Mixer {
    fn elapsed(&self, view: &View) -> u64 {
        self.previous
            .as_ref()
            .filter(|v| v.run == view.run)
            .map_or(1, |v| view.tick.saturating_sub(v.tick))
    }

    fn update(&mut self, map: &Layout, view: &View, listener: usize, yaw: f32) {
        let first = self
            .previous
            .as_ref()
            .is_none_or(|v| v.run != view.run || view.tick < v.tick);
        if first {
            self.stride = [0.; MAX];
            self.hoof_stride = 0.;
            self.synth = synth::Synth::new(map.seed);
            self.previous = Some(view.clone());
        }
        let prev = self.previous.as_ref().unwrap();
        let pos = view.players[listener].body.pos;
        let f = forward(yaw);
        let ears = Ears {
            map,
            pos,
            right: p(f.z, -f.x),
            gate: view.gate,
        };
        let s = &mut self.synth;
        s.music.follow(pos.z, view, prev, first);
        s.water.target = ears.at(p(-5.6, 44.5), 8.);
        s.wind.target = Stereo::pan(
            if (8. ..26.).contains(&pos.z) {
                0.45
            } else {
                1.
            },
            0.,
        );
        for (bird, tree) in s.birds.iter_mut().zip([p(-2.62, 5.5), p(2.53, 6.85)]) {
            bird.target = if view.clock < DUSK {
                ears.at(tree, 8.)
            } else {
                Stereo::default()
            };
        }
        if prev.clock < DUSK && view.clock >= DUSK {
            s.bell.strike();
        }
        if s.bell.active() {
            s.bell.pan.target = ears.at(p(0.2, 5.9), 48.);
        }

        // The moving door shouldn't occlude its own timber or its end stops.
        let gate = Ears { gate: 1., ..ears }.at(p(0., GATE), 8.);
        let travel = view.gate - prev.gate;
        let stopped = view.gate == 0. || view.gate == 1.;
        if travel != 0. && !stopped {
            s.timber.target = gate;
            s.rope.target = ears.at(map.plate, 6.);
            s.pitch = 72. + 13. * view.gate + 4. * travel.signum();
            if (view.gate * 7.) as u8 != (prev.gate * 7.) as u8 {
                s.pawl.strike();
                s.pawl.pan.target = gate;
            }
        } else {
            s.timber.target = Stereo::default();
            s.rope.target = Stereo::default();
        }
        if travel != 0. && stopped {
            s.knock.strike();
            s.knock.pan.target = gate;
        }
        if view.latched && !prev.latched {
            s.latch.strike();
            s.latch.pan.target = ears.at(map.latch, 5.);
        }
        if view.load > 0. && prev.load == 0. && !s.plate.active() {
            s.plate.strike();
            s.plate.pan.target = ears.at(map.plate, 6.);
        }
        if view.apple.is_some() != prev.apple.is_some() {
            s.pickup = view.apple.is_none();
            s.fruit.strike();
            s.fruit.pan.target = ears.at(view.apple.or(prev.apple).unwrap(), 3.5);
        }
        if view.goat.alive {
            if view.scared && !prev.scared {
                s.bleat.strike();
            }
            if view.feeding && !prev.feeding {
                s.crunch.strike();
            }
            let moved = view.goat.pos.dist(prev.goat.pos);
            if view.goat.moving && prev.goat.alive && moved < 1. {
                self.hoof_stride += moved;
                if self.hoof_stride >= 0.78 {
                    self.hoof_stride -= 0.78;
                    s.hooves.strike();
                }
            } else {
                self.hoof_stride = 0.;
            }
            s.bleat.pan.target = ears.at(view.goat.pos, 7.);
            s.crunch.pan.target = s.bleat.pan.target;
            s.hooves.pan.target = s.bleat.pan.target;
        }
        if view.hunter.alive && view.clock >= NIGHT {
            if prev.clock < NIGHT || (view.hunter.moving && !prev.hunter.moving) {
                s.growl.strike();
            }
            s.growl.pan.target = ears.at(view.hunter.pos, 8.);
        }

        // Integrate real displacement, so pushing into a wall stays quiet and
        // hauling the weight slows the cadence. Ignore revives and teleports.
        for (i, pl) in view.players.iter().enumerate() {
            let old = prev.players[i];
            let distance = pl.body.pos.dist(old.body.pos);
            if !pl.online
                || !old.online
                || pl.life != Life::Awake
                || old.life != Life::Awake
                || !pl.body.moving
                || distance > 1.4
            {
                self.stride[i] = 0.;
                continue;
            }
            self.stride[i] += distance;
            if self.stride[i] >= 1.35 {
                self.stride[i] -= 1.35;
                let step = &mut s.steps[i];
                step.hit.strike();
                step.left = !step.left;
                step.surface = Surface::at(map, pl.body.pos);
                step.variation =
                    (wire::stream(view.tick, i as u64) as i64) as f32 / i64::MAX as f32;
                step.hit.pan.target = if i == listener {
                    Stereo::pan(1., if step.left { -0.12 } else { 0.12 })
                } else {
                    ears.at(pl.body.pos, 3.5)
                };
            }
        }
        self.previous = Some(view.clone());
    }
}
