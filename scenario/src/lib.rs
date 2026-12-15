//! A black-box walker. It receives exactly the view a remote player gets.

/// Let the review camera and network settle before the first movement.
pub const SETTLE_TICKS: u32 = 88;
use wire::*;
pub mod country;
mod navigation;
mod passing;
pub use country::detour;
pub use navigation::{return_route, route};
/// Allow a full outward and return traverse within one day of daylight.
pub const VOYAGE_TICKS: u32 = DUSK;
#[derive(Debug, Clone, Copy)]
enum Step {
    Walk(P),
    Face(P),
    Cradle,
    Look(P, f32),
    BackAway { destination: P, look: P },
    Use(Action),
    Wait(u32),
    Open,
    Landfall,
    MotherShip,
    Latched,
    InspectPan(P),
    Roll(P),
    Raised,
}
#[derive(Default)]
pub struct Walk {
    steps: std::collections::VecDeque<Step>,
    pub index: usize,
    seed: u64,
}
impl Walk {
    /// Walk to the upper edge of the market and stop. The final zero input
    /// persists. No residents or animals can tell this apart from a player.
    pub fn watch(m: &Layout, call: bool) -> Self {
        use Step::*;
        let mut steps = Self::landing(m.seed);
        let at = inlet::site(m.seed).market;
        let street = terrain::town::route(m.seed);
        let anchor = street
            .iter()
            .copied()
            .min_by(|a, b| a.dist(at).total_cmp(&b.dist(at)))
            .expect("market street");
        for &p in street {
            steps.push_back(Walk(p));
            if p == anchor {
                break;
            }
        }
        steps.extend([Look(at, -0.12), Wait(1)]);
        if call {
            steps.extend([Wait(15 * HZ), Use(Action::Call), Wait(1)]);
        }
        Self {
            steps,
            index: 0,
            seed: m.seed,
        }
    }
    fn landing(seed: u64) -> std::collections::VecDeque<Step> {
        use Step::*;
        [
            Walk(flagship::origin(seed) + p(0., flagship::HALF.z - 0.40)),
            Walk(harbor::boat(seed, 0) + p(0., 2.8)),
            Wait(32),
            Use(Action::Use),
            Landfall,
            Walk(harbor::berth(seed) + p(-0.40, 3.75)),
            Walk(harbor::pier(seed).center),
            Walk(inlet::site(seed).landing),
        ]
        .into()
    }

    /// A reproducible experiment with the rail. These are ordinary public
    /// controls. Other players can load the pan or hold it together.
    fn outward(m: &Layout, guide: bool) -> std::collections::VecDeque<Step> {
        use Step::*;
        let mut steps = Self::landing(m.seed);
        let site = valley::lock::site(m.seed);
        let at = site.gate.center - p(0., 4.);
        for q in route(m) {
            steps.push_back(Walk(q));
            if q == at {
                if guide {
                    steps.extend([
                        Look(site.gate.center, 0.19),
                        Look(site.plate, -0.22),
                        InspectPan(site.plate),
                        Look(site.gate.center, -0.12),
                        Wait(26),
                        Walk(at),
                        Look(site.ballast, -0.12),
                        Walk(site.gate.center - p(0., 13.)),
                        Walk(site.ballast - p(0., 2.)),
                        Look(site.ballast, -0.39),
                        Roll(site.plate),
                        Look(site.gate.center, 0.12),
                        Raised,
                        Walk(at),
                    ]);
                } else {
                    steps.push_back(Raised);
                }
            }
        }
        steps
    }
    pub fn approach(m: &Layout) -> Self {
        let mut steps = Self::outward(m, true);
        steps.push_back(Step::Walk(m.barrel - p(0., 1.26)));
        steps.push_back(Step::Face(m.barrel));
        Self {
            steps,
            index: 0,
            seed: m.seed,
        }
    }
    pub fn route(m: &Layout, fruit: bool) -> Self {
        Self::voyage(m, fruit, return_route(m))
    }
    /// A control for comparing the return after learning a shorter route.
    /// The simulation and the generated mechanisms are identical in both.
    pub fn retrace(m: &Layout, fruit: bool) -> Self {
        Self::voyage(m, fruit, route(m).into_iter().rev())
    }
    fn voyage(m: &Layout, fruit: bool, home: impl IntoIterator<Item = P>) -> Self {
        use Step::*;
        let mut steps = Self::outward(m, true);
        if fruit {
            steps.extend([
                Walk(m.food - p(0., 1.2)),
                Face(m.food),
                Use(Action::Use),
                Walk(p(0., m.plate.z - 2.)),
                Walk(m.plate - p(0., 2.10)),
                Walk(m.plate - p(0., m.half_plate + 0.11)),
                Face(m.plate),
                Use(Action::Drop),
                BackAway {
                    destination: p(0., m.plate.z - 3.3),
                    look: m.plate * 0.7 + p(0., GATE) * 0.3,
                },
                Wait(115),
            ]);
        } else {
            steps.extend([
                Walk(m.barrel - p(0., 1.26)),
                Face(m.barrel),
                Use(Action::Use),
                Walk(m.plate - p(0., 1.25)),
                Wait(14),
                Use(Action::Use),
                Walk(p(0., m.plate.z - 1.5)),
            ]);
        }
        steps.extend([
            Face(p(0., GATE)),
            Open,
            Walk(p(0., 38.)),
            Walk(p(0., 41.6)),
            Face(m.latch),
            Use(Action::Use),
            Wait(18),
            Walk(p(0., 45.65)),
            Face(m.prize),
            Use(Action::Use),
            Wait(voyage::OPEN as u32 + 8),
            Use(Action::Use),
            Wait(46),
            Walk(p(0., 37.)),
            Walk(p(0., 29.)),
        ]);
        steps.extend(home.into_iter().map(Walk));
        let socket = harbor::cradle(m.seed, harbor::ARRIVAL);
        steps.extend([
            Walk(inlet::site(m.seed).landing),
            Walk(harbor::pier(m.seed).center),
            Walk(harbor::berth(m.seed) + p(0.10, 2.85)),
            Use(Action::Use),
            MotherShip,
            Walk(flagship::origin(m.seed) + p(0.13, flagship::HALF.z - 0.76)),
            Walk(socket + p(-1.03, 0.83)),
            Look(socket, -0.76),
            Wait(14),
            Use(Action::Use),
            Wait(HZ * 2),
            Look(harbor::beacon(m.seed), 0.56),
            Wait(50),
        ]);
        Self {
            steps,
            index: 0,
            seed: m.seed,
        }
    }
    /// Review the same route with time to notice the trades, the wheel and the return.
    /// These are ordinary view inputs, with no changes to the world or the player's speed.
    pub fn tour(m: &Layout, fruit: bool) -> Self {
        use Step::*;
        let mut walk = Self::route(m, fruit);
        let mut steps = std::collections::VecDeque::new();
        let route = Self::outward(m, true);
        steps.extend([
            Look(harbor::beacon(m.seed), 0.17),
            Wait(24),
            Cradle,
            Wait(25),
            Look(inlet::site(m.seed).landing, 0.07),
        ]);
        let street = terrain::town::route(m.seed);
        let site = inlet::site(m.seed);
        let stop = |point: P| {
            street
                .iter()
                .enumerate()
                .min_by(|(_, a), (_, b)| a.dist(point).total_cmp(&b.dist(point)))
                .map(|(i, _)| i)
                .unwrap()
        };
        let market = stop(site.market);
        let bridge = stop(site.bridge);
        let road_end = route.len() - Self::landing(m.seed).len();
        for (leg, step) in walk.steps.into_iter().enumerate() {
            steps.push_back(step);
            if let Some(phase) = leg
                .checked_sub(Self::landing(m.seed).len())
                .filter(|n| *n < route.len() - Self::landing(m.seed).len())
            {
                match phase {
                    n if n == market => steps.extend([
                        Look(site.market, -0.13),
                        Wait(64),
                        Look(site.well, 0.025),
                        Wait(27),
                    ]),
                    n if n == bridge => steps.extend([Look(site.wheel, 0.045), Wait(50)]),
                    n if n == road_end - 8 => steps.extend([
                        Walk(p(0., -20.1)),
                        Look(p(-0.5, -18.5), -0.78),
                        Wait(22),
                        Look(p(0., 8.), 0.18),
                    ]),
                    n if n == road_end - 7 => steps.extend([Look(p(0., 8.), 0.35), Wait(26)]),
                    n if n == road_end - 5 => steps.push_back(Wait(12)),
                    _ => (),
                }
            }
        }

        walk.steps = steps;
        walk
    }
    /// Follow the first open verge to a surviving stand. A change to
    /// the survey changes this optional review walk, never the forest.
    pub fn excursion(m: &Layout, fruit: bool) -> Self {
        use Step::*;
        let mut walk = Self::tour(m, fruit);
        let Some((from, foot, tree)) = detour(m.seed) else {
            return walk;
        };
        let Some(i) = walk
            .steps
            .iter()
            .position(|s| matches!(s, Walk(q) if *q==from))
        else {
            return walk;
        };
        let tail = walk.steps.split_off(i + 1);
        walk.steps.extend([
            Look(tree, 0.055),
            Wait(20),
            Walk(foot),
            Look(tree, 0.45),
            Wait(54),
            Look(valley::gates(m.seed)[0].center, 0.09),
            Wait(40),
            Walk(from),
        ]);
        walk.steps.extend(tail);
        walk
    }
    /// A second real socket client leads the walk and stands clear of the encounter.
    pub fn scout(m: &Layout) -> Self {
        let mut steps = Self::outward(m, true);
        steps.extend([Step::Walk(p(-m.side * 4.3, 31.)), Step::Face(m.plate)]);
        Self {
            steps,
            index: 0,
            seed: m.seed,
        }
    }
    /// Other players can take the road together and turn back as soon as
    /// the latch is in. Leave the narrow crossing clear for the carrier.
    pub fn escort(m: &Layout, slot: usize) -> Self {
        use Step::*;
        assert!((1..MAX).contains(&slot));
        let mut steps = Self::outward(m, false);
        // Spread out on the launch, leaving a clear central cargo lane.
        let side = if slot.is_multiple_of(2) { -1. } else { 1. };
        let passage = p(side * 0.53, flagship::HALF.z - 0.46);
        let aboard = p(side * 1.15, if slot == 1 { -0.9 } else { 1.25 });
        steps.drain(..4);
        steps.push_front(Walk(harbor::boat(m.seed, 0) + aboard));
        steps.push_front(Walk(flagship::origin(m.seed) + passage));
        if slot == 1 {
            steps.push_front(Wait(14));
        }
        let land = steps
            .iter()
            .position(|step| matches!(step, Landfall))
            .unwrap();
        steps.insert(land + 1, Wait(29 * slot as u32));
        let station = p(-m.side * (2.3 + slot as f32), 27.10 + slot as f32 * 0.36);
        steps.extend([
            Walk(station),
            Look(m.latch, 0.),
            Latched,
            Wait(33 * slot as u32),
        ]);
        steps.extend(return_route(m).into_iter().map(Walk));
        steps.extend([
            Walk(inlet::site(m.seed).landing),
            Walk(harbor::pier(m.seed).center),
            Walk(harbor::berth(m.seed) + p(0., 3.89)),
            Walk(harbor::berth(m.seed) + p(0., aboard.z)),
            Walk(harbor::berth(m.seed) + aboard),
            Look(flagship::cradle(m.seed), -0.15),
            MotherShip,
            Wait(115 + slot as u32 * 25),
            Walk(harbor::boat(m.seed, 0) + p(0., aboard.z)),
            Walk(flagship::origin(m.seed) + passage),
            Walk(flagship::origin(m.seed) + p(side * 1.61, if slot == 1 { 5.25 } else { 7.25 })),
            Look(flagship::cradle(m.seed), -0.31),
        ]);
        Self {
            steps,
            index: 0,
            seed: m.seed,
        }
    }
    /// The suffix capture reconnects with empty hands. Physically reclaim
    /// the dropped relic before resuming the outstanding walking input.
    pub fn resume_return(m: &Layout, index: usize, v: &View) -> Self {
        let mut walk = Self::route(m, false);
        walk.steps.drain(..index);
        walk.index = index;
        if v.found && !v.won && v.cargo.grip == harbor::Grip::Free {
            for step in [
                Step::Wait(13),
                Step::Use(Action::Use),
                Step::Face(v.cargo.item.pos),
            ] {
                walk.steps.push_front(step);
            }
        }
        walk
    }
    pub fn done(&self) -> bool {
        self.steps.is_empty()
    }
    /// Include the outstanding public action when a trace stalls.
    pub fn pending(&self) -> String {
        format!("{:?}", self.steps.front())
    }
    pub fn next(&mut self, v: &View, id: usize) -> Input {
        let pl = v.players[id];
        let pos = pl.body.pos;
        // A companion may already have latched the gate. The loaded pan
        // is now occupied by real ballast, so do not walk into it to try
        // the same experiment again. Keep the lift clearance check.
        if v.lock.caught && matches!(self.steps.front(), Some(Step::InspectPan(_))) {
            let passed = self
                .steps
                .iter()
                .position(|s| matches!(s, Step::Raised))
                .expect("a pressure test must be followed by a lift check");
            self.steps.drain(..passed);
            self.index += passed;
        }
        let mut c = Input {
            seq: pl.ack + 1,
            yaw: pl.body.yaw,
            pitch: pl.pitch,
            ..Default::default()
        };
        let through = matches!(self.steps.front(), Some(Step::Walk(_)))
            && matches!(self.steps.get(1), Some(Step::Walk(_)));
        if let Some(s) = self.steps.front_mut() {
            let mut done = true;
            match s {
                Step::BackAway { destination, look } => {
                    let d = *destination - pos;
                    c.walk = d.unit() * (d.len() * 3.8).min(1.);
                    let target = (*look - pos).yaw();
                    let turn = (target - c.yaw + std::f32::consts::PI)
                        .rem_euclid(std::f32::consts::TAU)
                        - std::f32::consts::PI;
                    c.yaw += turn.clamp(-0.08, 0.08);
                    c.pitch += (-0.11 - c.pitch).clamp(-0.035, 0.035);
                    done = d.len() < 0.12;
                }
                Step::Cradle => {
                    let turn = (harbor::cradle(self.seed, v.tick) - pos).yaw() - c.yaw;
                    c.yaw += (turn * 0.24).clamp(-0.043, 0.043);
                    c.pitch += ((-0.40 - c.pitch) * 0.19).clamp(-0.033, 0.033);
                    done = turn.abs() < 0.02 && (c.pitch + 0.40).abs() < 0.02;
                }
                Step::Look(q, pitch) => {
                    let turn = ((*q - pos).yaw() - c.yaw + std::f32::consts::PI)
                        .rem_euclid(std::f32::consts::TAU)
                        - std::f32::consts::PI;
                    c.yaw += (turn * 0.25).clamp(-0.062, 0.062);
                    c.pitch += (*pitch - c.pitch).clamp(-0.022, 0.022);
                    done = turn.abs() < 0.025 && (c.pitch - *pitch).abs() < 0.02;
                }
                Step::Walk(q) | Step::InspectPan(q) | Step::Face(q) => {
                    let d = *q - pos;
                    let shared_bend = through && passing::sharing(v, id, *q);
                    let moving = !matches!(s, Step::Face(_));
                    let turn = (d.yaw() - c.yaw + std::f32::consts::PI)
                        .rem_euclid(std::f32::consts::TAU)
                        - std::f32::consts::PI;
                    let pitch = if moving {
                        let aim = pos + d.unit() * 2.5;
                        let grade = port::floor(self.seed, aim) - port::floor(self.seed, pos);
                        if harbor::aboard(pos, v.crossing.boat(self.seed)) {
                            if d.z > 0. { 0.085 } else { -0.22 }
                        } else {
                            (-0.055 + 0.55 * grade.atan2(2.5)).clamp(-0.31, 0.19)
                        }
                    } else {
                        -0.45
                    };
                    c.pitch += (pitch - c.pitch).clamp(-0.055, 0.055);
                    if d.len() > 0.115 && !shared_bend {
                        c.yaw += (turn * 0.42).clamp(-0.087, 0.087);
                        if moving && turn.abs() < 0.25 {
                            c.walk = passing::steer(v, id, d) * (d.len() * 3.8).min(1.);
                        }
                        done = !moving && turn.abs() < 0.04 && (c.pitch - pitch).abs() < 0.04;
                    }
                }
                Step::Roll(pan) => {
                    done = v.lock.caught || v.lock.ballast.pos.z >= pan.z + 0.42;
                    if !done {
                        c.walk = p((pan.x - pos.x) * 4., 1.).unit();
                        c.pitch += (-0.38 - c.pitch).clamp(-0.035, 0.035);
                    }
                }
                Step::Raised => done = v.lock.caught && v.lock.lift > 2.,
                Step::Use(a) => c.action = *a,
                Step::Wait(t) => {
                    *t -= 1;
                    done = *t == 0
                }
                Step::Open => done = v.gate > 0.96,
                Step::Latched => done = v.latched,
                Step::Landfall => done = v.crossing.shore(),
                Step::MotherShip => done = v.crossing.ship(),
            }
            if done {
                self.steps.pop_front();
                self.index += 1;
            }
        }
        c
    }
}
