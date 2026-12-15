//! A black-box walker. It receives exactly the view a remote player gets.
use wire::*;
#[derive(Debug, Clone, Copy)]
enum Step {
    Walk(P),
    Face(P),
    Look(P, f32),
    BackAway { destination: P, look: P },
    Use(Action),
    Wait(u32),
    Open,
}
#[derive(Default)]
pub struct Walk {
    steps: std::collections::VecDeque<Step>,
    pub index: usize,
}
impl Walk {
    pub fn route(m: &Layout, fruit: bool) -> Self {
        use Step::*;
        let mut steps = std::collections::VecDeque::new();
        steps.extend(m.route().map(Walk));
        if fruit {
            steps.extend([
                Walk(m.food - p(0., 1.2)),
                Face(m.food),
                Use(Action::Use),
                Walk(p(0., m.plate.z - 2.)),
                Walk(m.plate - p(0., 1.22)),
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
            Walk(p(0., 45.65)),
            Face(m.prize),
            Use(Action::Use),
            Wait(30),
            Walk(p(0., 37.)),
            Walk(p(0., 29.)),
        ]);
        steps.extend(m.route().into_iter().rev().map(Walk));
        steps.push_back(Walk(p(0., 0.)));
        steps.push_back(Wait(12));
        Self { steps, index: 0 }
    }
    /// Review the same route with time to notice the trades, the wheel and the return.
    /// These are ordinary view inputs, with no changes to the world or the player's speed.
    pub fn tour(m: &Layout, fruit: bool) -> Self {
        use Step::*;
        let mut walk = Self::route(m, fruit);
        let mut steps = std::collections::VecDeque::new();
        steps.extend([
            Look(p(-1.25, 3.3), -0.09),
            Wait(72),
            Look(p(0.25, 6.), 0.05),
            Wait(64),
        ]);
        for step in walk.steps {
            steps.push_back(step);
            if let Walk(q) = step
                && q == p(0., 41.6)
            {
                steps.extend([Look(p(-5.6, 44.5), 0.09), Wait(63)]);
            }
        }
        steps.extend([Look(p(-1.65, 3.45), 0.015), Wait(45)]);
        walk.steps = steps;
        walk
    }
    /// A second real socket client leads the walk and stands clear of the encounter.
    pub fn scout(m: &Layout) -> Self {
        let mut steps = std::collections::VecDeque::from(m.route().map(Step::Walk));
        steps.extend([Step::Walk(p(-m.side * 4.3, 31.)), Step::Face(m.plate)]);
        Self { steps, index: 0 }
    }
    pub fn done(&self) -> bool {
        self.steps.is_empty()
    }
    pub fn next(&mut self, v: &View, id: usize) -> Input {
        let pl = v.players[id];
        let pos = pl.body.pos;
        let mut c = Input {
            seq: pl.ack + 1,
            yaw: pl.body.yaw,
            pitch: pl.pitch,
            ..Default::default()
        };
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
                Step::Look(q, pitch) => {
                    let turn = ((*q - pos).yaw() - c.yaw + std::f32::consts::PI)
                        .rem_euclid(std::f32::consts::TAU)
                        - std::f32::consts::PI;
                    c.yaw += (turn * 0.25).clamp(-0.062, 0.062);
                    c.pitch += (*pitch - c.pitch).clamp(-0.022, 0.022);
                    done = turn.abs() < 0.025 && (c.pitch - *pitch).abs() < 0.02;
                }
                Step::Walk(q) | Step::Face(q) => {
                    let d = *q - pos;
                    let moving = matches!(s, Step::Walk(_));
                    let turn = (d.yaw() - c.yaw + std::f32::consts::PI)
                        .rem_euclid(std::f32::consts::TAU)
                        - std::f32::consts::PI;
                    let pitch = if moving { -0.06 } else { -0.45 };
                    c.pitch += (pitch - c.pitch).clamp(-0.055, 0.055);
                    if d.len() > 0.115 {
                        c.yaw += turn.clamp(-0.115, 0.115);
                        if moving && turn.abs() < 0.25 {
                            c.walk = d.unit() * (d.len() * 3.8).min(1.);
                        }
                        done = !moving && turn.abs() < 0.04 && (c.pitch - pitch).abs() < 0.04;
                    }
                }
                Step::Use(a) => c.action = *a,
                Step::Wait(t) => {
                    *t -= 1;
                    done = *t == 0
                }
                Step::Open => done = v.gate > 0.96,
            }
            if done {
                self.steps.pop_front();
                self.index += 1;
            }
        }
        c
    }
}
