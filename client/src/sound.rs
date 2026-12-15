//! Presentation only. The optional LAB_AUDIO file contains the same interleaved
//! 48 kHz signed little-endian stereo samples sent to the playback queue.
mod capture;
mod music;
mod output;
mod residents;
mod synth;
#[cfg(test)]
mod tests;

use wire::{DUSK, GATE, HZ, Layout, Life, MAX, NIGHT, P, View, forward, p};

const RATE: usize = 48_000;
const FRAMES: usize = RATE / HZ as usize;
type Pcm = [u8; FRAMES * 4];

pub struct Sound {
    output: Option<output::Output>,
    capture: Option<capture::Capture>,
    mixer: Mixer,
}

impl Sound {
    pub fn start() -> Self {
        let capture = capture::Capture::start();
        Self {
            output: output::Output::start(),
            capture,
            mixer: Mixer::default(),
        }
    }

    pub fn update(
        &mut self,
        map: &Layout,
        view: &View,
        listener: usize,
        yaw: f32,
        people: &[wire::Resident; wire::RESIDENTS],
    ) {
        if (self.output.is_none() && self.capture.is_none()) || listener >= MAX {
            return;
        }
        // Cover skipped packets, bounding catch-up work after a long stall.
        // A frozen view (e.g. a wipe) still gets a block of ambience per reply.
        let ticks = self.mixer.elapsed(view).clamp(1, HZ as u64 / 4);
        for i in 1..=ticks {
            if i == ticks {
                self.mixer.update(map, view, listener, yaw);
                let f = forward(yaw);
                let ears = Ears {
                    map,
                    pos: view.players[listener].body.pos,
                    right: p(f.z, -f.x),
                    gate: view.gate,
                };
                for (npc, layer) in people.iter().zip(&mut self.mixer.synth.residents) {
                    layer.observe(npc, ears.at(npc.body.pos, 3.7));
                }
            }
            let pcm = self.mixer.synth.render();
            if let Some(file) = &mut self.capture
                && let Err(e) = file.push(pcm)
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
        if (-40.9..-38.2).contains(&z) && x.abs() < 1.45 {
            return Self::Planks;
        }
        if (-56.4..-51.7).contains(&z) && x.abs() < 3.5 {
            return Self::Stone;
        }
        if (-38. ..8.).contains(&z) {
            return if (x - wire::path_x(z)).abs() < 0.92 {
                Self::Earth
            } else {
                Self::Grass
            };
        }
        if (8. ..26.).contains(&z) {
            return Self::Stone;
        }
        // Match the winding orchard path and the spur to the scale in terrain().
        let distance = if z < 8. {
            (x - wire::lane(z)).abs()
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
    fn village(&self, source: P, radius: f32) -> Stereo {
        let level = ((8. - self.pos.z) / 12.).clamp(0., 1.);
        if level == 0. {
            return Stereo::default();
        }
        let Stereo(l, r) = self.at(source, radius);
        Stereo(l * level, r * level)
    }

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
        s.water.target = ears.village(wire::WHEEL, 8.);
        // Each slab slips on the shared world clock, even if no one is
        // listening. Crossing a time boundary handles dropped packets.
        let second = u64::from(HZ);
        let slot = view.tick / (13 * second);
        let slip = wire::stream(map.seed, 130 + slot);
        let onset = (slot * 13 + 4) * second + slip % (4 * second);
        if prev.tick < onset && onset <= view.tick && view.tick - onset < second {
            s.stone.strike();
            s.detune = 0.86 + (slip >> 56) as f32 * 0.001;
        }
        if s.stone.active() {
            let x = if slip & 128 == 0 { -13. } else { 11. };
            let Stereo(l, r) = ears.at(p(x, 7.9), 23.);
            let level = ((pos.z + 32.) / 12.).clamp(0., 1.) * ((26. - pos.z) / 10.).clamp(0., 1.);
            s.stone.pan.target = Stereo(l * level, r * level);
        }
        s.wind.target = Stereo::pan(
            if pos.z >= 8. {
                0.36
            } else {
                let field = ((pos.z - wire::VILLAGE_Z - 6.) / 12.).clamp(0., 1.);
                0.72 + 1.4 * field * ((9. - pos.z) / 9.).clamp(0., 1.)
            },
            0.,
        );
        for (bird, tree) in s
            .birds
            .iter_mut()
            .zip([wire::p(-4.15, -57.1), wire::p(0.27, -69.8)])
        {
            bird.target = if view.clock < DUSK {
                ears.village(tree, 8.)
            } else {
                Stereo::default()
            };
        }
        if prev.clock < DUSK && view.clock >= DUSK {
            s.bell.strike();
        }
        if s.bell.active() {
            s.bell.pan.target = ears.village(wire::p(7.4, -75.), 48.);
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
