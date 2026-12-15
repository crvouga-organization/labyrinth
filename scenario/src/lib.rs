//! A black-box walker. It receives exactly the view a remote player gets.
use wire::*;
#[derive(Debug, Clone, Copy)]
enum Step {
    Walk(P),
    Face(P),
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
                Walk(p(0., m.plate.z - 2.)),
                Face(m.plate),
                Wait(105),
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
