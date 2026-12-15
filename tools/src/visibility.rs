//! Trace the same walking eye in the expedition audit and the native stills.
//! This observer has no access to the controls or to the live authority.
use wire::{P, View, inlet, valley};
#[path = "sight.rs"]
mod sight;

#[derive(Default)]
pub struct Approach {
    pub entry: Option<u64>,
    pub mouth: Option<u64>,
    pub first_view: Option<(u64, P, f32)>,
    pub visible: Option<(usize, usize, usize)>,
    pub road: f32,
    scene: Option<sight::Landscape>,
    last: Option<(P, f32)>,
    next_sample: f32,
}

impl Approach {
    pub fn observe(&mut self, seed: u64, v: &View) {
        if self.mouth.is_some() {
            return;
        }
        let body = v.players[0].body;
        if self.entry.is_none() {
            if body.pos.dist(inlet::site(seed).exit) >= 0.45 {
                return;
            }
            self.entry = Some(v.tick);
        }
        if let Some((pos, y)) = self.last.replace((body.pos, body.y)) {
            self.road += body.pos.dist(pos).hypot(body.y - y);
        }
        // A curled bay can start beyond the gate in either world axis.
        let gate = valley::gates(seed)[0];
        let (along, side) = gate.offset(body.pos);
        if (0. ..1.).contains(&along) && side <= gate.half_width {
            self.mouth = Some(v.tick);
        }
        // Use the heading after physics. Report a blank horizon as a miss.
        if self.first_view.is_none() && self.road >= self.next_sample {
            self.next_sample = self.road + 5.;
            let visibility = self
                .scene
                .get_or_insert_with(|| sight::Landscape::new(seed))
                .trace(body.pos, body.y + 1.6, body.yaw);
            if visibility.contiguous >= 3 && visibility.layered >= 5 {
                self.first_view = Some((v.tick, body.pos, body.yaw));
                self.visible = Some((visibility.layered, visibility.courses, visibility.deepest));
            }
        }
    }
}
