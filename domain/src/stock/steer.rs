//! Local separation and cohesion follow Reynolds' steering behaviours
//! (https://www.red3d.com/cwr/steer/). The baked footway limits every step.
use super::*;
use std::f32::consts::{PI, TAU};
use wire::Life;

const SPACE: f32 = 2. * stock::BODY_RADIUS + 0.06;

fn visitors(view: &View) -> impl Iterator<Item = &wire::Player> {
    view.players
        .iter()
        .filter(|r| r.online && r.life == Life::Awake && r.body.alive)
}

#[test]
fn a_thirsty_ewe_waits_for_the_water_path_to_clear() {
    for &seed in wire::worlds::installed() {
        let farm = husbandry::site(seed);
        let flock = Flock::new(seed);
        let mut waiting = flock.sheep[0];
        waiting.thirst = 0.95;
        let mut here = flock.sheep.map(|e| e.pos);
        let mut claims = flock.sheep.map(|e| e.goal);
        here[1] = farm.drink;
        claims[1] = Goal::Rejoin;
        waiting.choose(0, farm, false, &here, &claims, &flock.patches, true);
        assert_ne!(waiting.goal, Goal::Bank);
        // Standing at the pasture edge still leaves the track in use.
        here[1] = farm.pasture;
        waiting.choose(0, farm, false, &here, &claims, &flock.patches, false);
        assert_ne!(waiting.goal, Goal::Bank);
        claims[1] = flock.sheep[1].goal;
        waiting.choose(0, farm, false, &here, &claims, &flock.patches, false);
        assert_eq!(waiting.goal, Goal::Bank);
    }
}

impl Ewe {
    fn call(&mut self) {
        if self.quiet == 0 {
            self.calling = 18;
            self.quiet = SECOND * (14 + (self.random % 12) as u16);
        }
    }

    pub(super) fn turn_to(&mut self, target: Goal) {
        if self.goal != target {
            self.goal = target;
            self.rethink = 0;
            self.chew = 0;
            self.browse = (18 + (self.random % 21) as u16) * SECOND;
        }
    }

    pub(super) fn sense(&mut self, f: &Farm, view: &View, old: &[Self; COUNT], i: usize) {
        let mut pressure = None;
        let mut strongest = 0.;
        for r in visitors(view) {
            let q = r.body.pos;
            let distance = q.dist(self.pos);
            let radius = if r.voice >= 65 {
                9.
            } else if r.body.moving {
                4.6
            } else {
                1.65
            };
            // Voices and footfalls can be heard around a bend. A silent
            // spectator must be close and in plain view to startle an ewe.
            let urgency = 1. - distance / radius;
            if urgency > strongest && (r.voice >= 65 || r.body.moving || f.clear_line(self.pos, q))
            {
                strongest = urgency;
                pressure = Some(q);
            }
        }
        if let Some(source) = pressure {
            if self.worry == 0 {
                self.call();
            }
            self.worry = 2 * SECOND;
            let away = (self.pos - source).unit();
            let aim = if away.len() < 0.8 {
                forward(self.yaw)
            } else {
                away
            };
            let lateral = p(aim.z, -aim.x);
            // Prefer to put distance between the animal and the intrusion,
            // but never run downhill into the pond or through a fence post.
            let mut best = self.pos;
            for step in [aim, aim + lateral, aim - lateral, lateral, lateral * -1.] {
                for d in [2.8, 1.4, 0.7] {
                    let q = self.pos + step.unit() * d;
                    if q.dist(source) > best.dist(source) && f.clear_line(self.pos, q) {
                        best = q;
                        break;
                    }
                }
            }
            self.turn_to(Goal::Away(best));
            return;
        }
        if self.worry > 0 {
            return;
        }
        let mut nearest = f32::INFINITY;
        for (j, peer) in old.iter().enumerate() {
            if i == j {
                continue;
            }
            let d = self.pos.dist(peer.pos);
            nearest = nearest.min(d);
            // Only a fresh alarm propagates. A neighbour cannot restart
            // the original alarm by repeating a call back at its source.
            if d < 5. && peer.worry > SECOND && peer.calling > 0 {
                self.worry = SECOND;
                self.turn_to(Goal::Away(self.pos));
                self.face(peer.pos);
                return;
            }
        }
        if nearest > 16. && self.pose != Pose::Rest && self.quiet == 0 {
            self.call();
        }
    }

    pub(super) fn choose(
        &mut self,
        i: usize,
        f: &Farm,
        night: bool,
        here: &[P; COUNT],
        claims: &[Goal; COUNT],
        patches: &[Patch; 6],
        splash: bool,
    ) {
        if self.worry > 0 {
            return;
        }
        if self.goal == Goal::Rejoin && self.pos.dist(f.pasture) > 3.5 {
            return;
        }
        let free = |goal: Goal| {
            claims
                .iter()
                .enumerate()
                .all(|(j, g)| i == j || *g != goal || here[j].dist(self.pos) > 14.)
        };
        let drinking = self.goal == Goal::Bank && self.thirst > 0.05;
        // A lone drinker leaves a gap in the little group. Wait until the
        // others are within earshot again before setting off. A neighbour
        // coming off the narrow water path needs the same space as one
        // heading down it. A familiar splash can prompt an earlier visit.
        let thirsty = self.thirst >= if splash { 0.38 } else { 0.67 }
            && here.iter().all(|q| self.pos.dist(*q) <= 14.)
            && free(Goal::Bank)
            && free(Goal::Rejoin);
        let hungry = self.hunger > if self.goal == Goal::Rack { 0.08 } else { 0.24 };
        if drinking || thirsty && (!night || self.thirst > 0.92) {
            self.turn_to(Goal::Bank);
        } else if hungry && self.knows_hay > 0 && free(Goal::Rack) {
            self.turn_to(Goal::Rack);
        } else if night || self.fatigue > 0.78 || self.goal == Goal::Bed && self.fatigue > 0.09 {
            self.turn_to(Goal::Bed);
        } else {
            if let Goal::Patch(k) = self.goal
                && patches[k].grams >= BITE
                && self.browse > 0
                && free(self.goal)
            {
                return;
            }
            // Prefer unclaimed shoots close to the flock. Grazing down
            // one patch changes the choice on the next circuit.
            let mut best = None;
            for (k, patch) in patches.iter().enumerate() {
                if !free(Goal::Patch(k)) {
                    continue;
                }
                let q = f.graze[k];
                let others = here
                    .iter()
                    .enumerate()
                    .filter(|&(j, _)| j != i)
                    .map(|(_, h)| q.dist(*h))
                    .fold(f32::INFINITY, f32::min);
                let score = f32::from(patch.grams)
                    - 3. * self.pos.dist(q)
                    - 6. * (others - 2.2).abs()
                    - if self.goal == Goal::Patch(k) {
                        200.
                    } else {
                        0.
                    };
                if best.is_none_or(|(s, _)| score > s) {
                    best = Some((score, k));
                }
            }
            if let Some((_, k)) = best {
                self.turn_to(Goal::Patch(k));
            }
        }
    }

    pub(super) fn face(&mut self, target: P) -> bool {
        let delta = ((target - self.pos).yaw() - self.yaw + PI).rem_euclid(TAU) - PI;
        let turn = if self.worry > 0 { 6. } else { 3.6 } * DT;
        self.yaw = (self.yaw + delta.clamp(-turn, turn)).rem_euclid(TAU);
        delta.abs() <= turn + 0.035
    }

    pub(super) fn travel(
        &mut self,
        i: usize,
        f: &Farm,
        goal: P,
        here: &[P; COUNT],
        view: &View,
        farmer: Option<Resident>,
    ) -> bool {
        let delta = goal - self.pos;
        if delta.len() <= 0.03 {
            self.speed = 0.;
            return true;
        }
        let obstacles = || {
            here.iter()
                .enumerate()
                .filter_map(|(j, &q)| (j != i).then_some(q))
                .chain(farmer.filter(|r| r.body.alive).map(|r| r.body.pos))
                .chain(visitors(view).map(|r| r.body.pos))
        };
        self.rethink = self.rethink.saturating_sub(1);
        if self.rethink == 0 || (self.pos.dist(self.next) < 0.04 && self.speed > 0.) {
            let ahead = delta.unit();
            let here = self.pos;
            let blocked = obstacles()
                .filter(|&q| {
                    let d = q - here;
                    let along = d.dot(ahead);
                    along > 0. && along < 1.6 && (d - ahead * along).len() < SPACE
                })
                .min_by(|a, b| a.dist(here).total_cmp(&b.dist(here)));
            self.next = if blocked.is_none() && delta.len() < 6. && f.clear_line(here, goal) {
                goal
            } else {
                f.lead(here, goal, blocked).unwrap_or(here)
            };
            self.rethink = 12;
        }
        let remain = self.pos.dist(self.next);
        if remain < 0.005 || !self.face(self.next) {
            self.speed = 0.;
            self.pose = Pose::Alert;
            return false;
        }
        let cruise = if self.worry > 0 {
            2.6
        } else {
            1.13 + 0.04 * i as f32
        };
        let step = (self.speed + DT * 5.).min(cruise) * DT;
        let course = (self.next - self.pos).unit();
        let mut q = self.pos + course * step.min(remain);
        let blocked = |q: P| obstacles().find(|p| q.dist(*p) < SPACE.min(self.pos.dist(*p)));
        if let Some(other) = blocked(q) {
            // A bend can place a neighbour across the *next* step even
            // when it is behind us relative to the distant destination.
            // Slide the heading along their personal space only if doing
            // so advances us. Never pass through a third animal or a post.
            let normal = (self.pos - other).unit();
            let tangent = course - normal * normal.dot(course);
            if tangent.len() > 0.55 {
                q = self.pos + tangent.unit() * step.min(remain);
            }
        }
        if blocked(q).is_some() || !f.clear_line(self.pos, q) {
            self.pose = Pose::Alert;
            self.speed = 0.;
            return false;
        }
        self.speed = q.dist(self.pos) / DT;
        self.pos = q;
        self.pose = if self.worry > 0 {
            Pose::Alert
        } else {
            Pose::Walk
        };
        false
    }
}
