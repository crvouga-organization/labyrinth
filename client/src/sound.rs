//! Presentation only. The optional LAB_AUDIO file contains the same interleaved
//! 48 kHz signed little-endian stereo samples sent to the playback queue.
mod air;
mod birds;
mod capture;
mod doors;
mod inlet;
mod market;
mod mechanisms;
mod music;
mod output;
mod residents;
mod rib;
pub(crate) use residents::ResidentVoice;
mod stock;
mod synth;
#[cfg(test)]
mod tests;
mod wet;

use wire::{
    DUSK, GATE, HZ, Layout, Life, MAX, NIGHT, P, View, forward, harbor, p, region,
    terrain::town,
    valley::{self, lock, wicket},
};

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
        Self {
            output: if crate::frame_cost::offscreen()
                || std::env::var_os("LAB_CAPTURE_ONLY").is_some()
            {
                None
            } else {
                output::Output::start()
            },
            capture: capture::Capture::start(),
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
        birds: &[wire::Bird; wire::BIRDS],
        sheep: &wire::stock::Flock,
    ) {
        if self.output.is_none() && self.capture.is_none() {
            return;
        }
        if listener >= MAX {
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
                    doors: view.doors,
                    wickets: view.wickets,
                    lock: view.lock,
                };
                let head = view.players[listener].body.y + 1.6;
                let mut foreground = self.mixer.synth.trade.foreground();
                for (npc, layer) in people.iter().zip(&mut self.mixer.synth.residents) {
                    let pan = if npc.body.alive && npc.job != wire::Job::Sleep {
                        ears.elevated(npc.body.pos, 3.7, npc.body.y + 1.6 - head)
                    } else {
                        Stereo::default()
                    };
                    layer.observe(map, npc, pan);
                    if pan.0 + pan.1 >= 0.02
                        && npc.job == wire::Job::Tend
                        && npc.body.pos.dist(wire::haven::site(map.seed).farm) < 1.
                    {
                        layer.gather(view.crop, pan);
                    }
                    foreground = foreground.max(layer.foreground());
                }
                let call = self.mixer.synth.sheep.observe(sheep, &ears, head);
                self.mixer.synth.music.listen(foreground.max(call));
                for (bird, voice) in birds.iter().zip(&mut self.mixer.synth.birds) {
                    voice.observe(bird, &ears, head);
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
    joint: P,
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
        let seed = map.seed;
        let plate = pos - map.plate;
        if plate.x.abs().max(plate.z.abs()) < map.half_plate {
            return Self::Planks;
        }
        let site = wire::inlet::site(seed);
        for deck in [harbor::pier(seed), town::bridge(seed)] {
            if deck.contains(pos, 0.) && region::height(seed, pos.x, pos.z) <= deck.top {
                return Self::Planks;
            }
        }
        if pos.dist(site.well) < wire::port::WELL_RADIUS + 2.8 || valley::grid::inside_yard(pos) {
            return Self::Stone;
        }
        let works = lock::site(seed);
        let rail = pos - works.plate;
        if (rail.x.abs() <= lock::PAN && (-lock::RUN - lock::ROLL..=lock::PAN).contains(&rail.z))
            || valley::gates(seed)
                .iter()
                .chain([&works.gate, &works.shortcut])
                .any(|door| {
                    let (along, side) = door.offset(pos);
                    along.abs() <= 3. && side <= door.half_width
                })
            || wicket::sites(seed)
                .iter()
                .any(|w| w.center.dist(pos) < wicket::HALF + 0.35)
        {
            return Self::Stone;
        }
        if valley::works(seed, pos) {
            return if valley::tread(seed, pos) < 1.35 {
                Self::Stone
            } else {
                Self::Grass
            };
        }
        let earth = town::wear(seed, pos) >= 0.25
            || wire::tracks::distance(seed, pos) < 1.4
            || wire::haven::site(seed).field(pos);
        if earth { Self::Earth } else { Self::Grass }
    }
}

// The warm side of the score follows the occupied yards and the landing,
// including the short crossing from the mooring. A lateral departure fades
// the music exactly as a walk up the road does.
fn village_depth(seed: u64, pos: P) -> f32 {
    let site = wire::inlet::site(seed);
    let shore = [
        site.market,
        site.well,
        site.wheel,
        site.bridge,
        site.landing,
    ]
    .into_iter()
    .map(|center| pos.dist(center))
    .fold(f32::INFINITY, f32::min);
    let start = harbor::boat(seed, 0);
    let course = site.landing - start;
    let u = ((pos - start).dot(course) / course.dot(course).max(0.001)).clamp(0., 1.);
    let inlet = pos.dist(start + course * u);
    let mut depth = (16. - shore).max(8. - inlet);
    // Outlying yards belong to the settlement too. A nearby cottage
    // shelters the player even when the market is beyond earshot.
    let local = pos - site.origin;
    if depth < 10.
        && local.x.abs() < wire::inlet::HALF.x + 10.
        && local.z.abs() < wire::inlet::HALF.z + 10.
    {
        let mut nearest = f32::INFINITY;
        for home in town::plots(seed) {
            let d = pos - home.center;
            let x = (d.x.abs() - home.half.x).max(0.);
            let z = (d.z.abs() - home.half.z).max(0.);
            nearest = nearest.min(x * x + z * z);
        }
        depth = depth.max(10. - nearest.sqrt());
    }
    depth
}

#[derive(Clone, Copy)]
struct Surroundings {
    village: f32,
    interior: f32,
    wall: f32,
    gallery: bool,
}

impl Surroundings {
    fn at(map: &Layout, pos: P) -> Self {
        let interior = valley::depth_at(map.seed, pos);
        Self {
            village: village_depth(map.seed, pos),
            interior,
            wall: (-interior).max(0.),
            gallery: pos.dist(p(0., GATE)) < 22. || pos.dist(map.prize) < 12.,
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
    doors: valley::Lifts,
    wickets: valley::wicket::Angles,
    lock: valley::lock::State,
}

impl Ears<'_> {
    fn in_yards(&self, depth: f32, source: P, half: P, radius: f32) -> Stereo {
        let level = (depth / 6.).clamp(0., 1.);
        if level == 0. {
            return Stereo::default();
        }
        // Trace to the near face of a solid source. Its own housing must
        // not absorb the wheel splash or bell, but intervening walls can.
        let q = self.pos - source;
        let scale = (q.x.abs() / half.x).max(q.z.abs() / half.z).max(1.);
        let near = source + q * (1. / scale);
        let Stereo(l, r) = self.transmit(source, near, radius, 0.);
        Stereo(l * level, r * level)
    }

    fn at(&self, source: P, radius: f32) -> Stereo {
        self.elevated(source, radius, 0.)
    }

    fn elevated(&self, source: P, radius: f32, rise: f32) -> Stereo {
        self.transmit(source, source, radius, rise)
    }

    fn transmit(&self, source: P, near: P, radius: f32, rise: f32) -> Stereo {
        let offset = source - self.pos;
        // Layout::clear samples every ten centimetres. Fade to silence before
        // the cutoff and never trace across unloaded countryside.
        let distance = (offset.dot(offset) + rise * rise).sqrt();
        let limit = (radius * 7.).min(48.);
        if distance >= limit {
            return Stereo::default();
        }
        let fade = ((limit - distance) / (limit * 0.25)).min(1.);
        let range = distance / radius;
        let transmission = if self
            .map
            .unobstructed(self.pos, near, self.gate, self.doors, 1.6)
            && !valley::wicket::blocked(self.map.seed, self.pos, near, self.wickets)
            && !valley::lock::blocked(self.map.seed, self.pos, near, &self.lock, 1.6)
        {
            1.
        } else {
            0.24
        };
        Stereo::pan(
            fade * transmission / (1. + range * range),
            0.82 * offset.dot(self.right) / distance.max(0.0001),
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
            doors: view.doors,
            wickets: view.wickets,
            lock: view.lock,
        };
        let s = &mut self.synth;
        let here = Surroundings::at(map, pos);
        let sky = wire::weather::at(map.seed, view);
        s.wind.target = s.air.observe(map.seed, pos, view.tick, here, sky);
        s.reflection
            .listen(map.seed, listener, view.players[listener].body);
        s.music.settlement(
            wire::biome::island(map.seed).people(),
            wire::commerce::site(map.seed).abandoned,
            sky.rain,
        );
        s.music.follow(here, view, prev, first);
        s.trade
            .observe(&ears, view.players[listener].body.y + 1.6, view, prev);
        s.doors.observe(&ears, view, prev);
        let catch = s.works.observe(&ears, view, prev);
        s.music.caught(catch);
        s.inlet.observe(&ears, view, prev);
        let port = wire::inlet::site(map.seed);
        s.water.target = if here.village > 0. {
            let wheel = wire::port::wheel(map.seed);
            ears.in_yards(here.village, wheel.center, wheel.half, 8.)
        } else {
            Stereo::default()
        };
        s.wheel(map.seed, view.tick);
        // Each slab slips on the shared world clock, even if no one is
        // listening. Crossing a time boundary handles dropped packets.
        let second = u64::from(HZ);
        let slot = view.tick / (13 * second);
        let slip = wire::stream(map.seed, 130 + slot);
        let onset = (slot * 13 + 4) * second + slip % (4 * second);
        if prev.tick < onset && onset <= view.tick && view.tick - onset < second && here.wall < 48.
        {
            s.stone.strike();
            s.detune = 0.86 + (slip >> 56) as f32 * 0.001;
            // Pick the closest of the joints under stress at this instant.
            // Keep it fixed throughout the rumble, even if the player moves.
            let side = if slip & 128 == 0 { -1. } else { 1. };
            self.joint = p(side * 12., 7.9);
            for b in map
                .blocks
                .iter()
                .filter(|b| b.center.z > 0. && b.center.x.abs() > 14.)
                .copied()
                .chain(valley::local_walls(map.seed, region::key(pos)).copied())
            {
                let joint = b.center
                    + p(
                        b.half.x * side,
                        if slip & 32 == 0 { b.half.z } else { -b.half.z },
                    );
                if pos.dist(joint) < pos.dist(self.joint) {
                    self.joint = joint;
                }
            }
        }
        if s.stone.active() {
            s.stone.pan.target = ears.at(self.joint, 23.);
        }
        if prev.clock < DUSK && view.clock >= DUSK {
            s.bell.strike();
        }
        if s.bell.active() {
            s.bell.pan.target =
                ears.in_yards(here.village, port.market, wire::port::MARKET_HALF, 48.);
        }

        // The moving door shouldn't occlude its own timber or its end stops.
        let travel = view.gate - prev.gate;
        let gate = if travel != 0. {
            Ears { gate: 1., ..ears }.at(p(0., GATE), 8.)
        } else {
            Stereo::default()
        };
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
            if s.bleat.active() || s.crunch.active() || s.hooves.active() {
                s.bleat.pan.target = ears.at(view.goat.pos, 7.);
                s.crunch.pan.target = s.bleat.pan.target;
                s.hooves.pan.target = s.bleat.pan.target;
            }
        }
        if view.hunter.alive && view.clock >= NIGHT {
            if prev.clock < NIGHT || (view.hunter.moving && !prev.hunter.moving) {
                s.growl.strike();
            }
            if s.growl.active() {
                s.growl.pan.target = ears.at(view.hunter.pos, 8.);
            }
        }

        // Integrate real displacement, so pushing into a wall stays quiet and
        // hauling the weight slows the cadence. Ignore revives and teleports.
        for (i, pl) in view.players.iter().enumerate() {
            let old = prev.players[i];
            let drift = view.crossing.drift(map.seed, prev.crossing, old.body);
            let distance = pl.body.pos.dist(old.body.pos + drift);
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
                step.surface = if harbor::aboard(pl.body.pos, view.crossing.boat(map.seed))
                    || wire::flagship::aboard(map.seed, pl.body.pos)
                {
                    Surface::Planks
                } else {
                    Surface::at(map, pl.body.pos)
                };
                step.wet = wet::Contact::at(
                    map.seed,
                    step.surface,
                    pl.body,
                    distance,
                    view.tick.saturating_sub(prev.tick),
                );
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
