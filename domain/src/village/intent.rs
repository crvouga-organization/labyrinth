//! Attention, memory and resolution of competing local demands. The observer,
//! the surroundings and a line of sight determine who is noticed.
use super::*;

pub(super) struct Scene<'a> {
    pub streets: Streets<'a>,
    pub map: &'a Layout,
    pub view: &'a View,
    pub calls: [bool; MAX],
}

impl Scene<'_> {
    fn seen(&self, body: Actor, q: P, distance: f32) -> bool {
        let dir = q - body.pos;
        let d = dir.len();
        d < distance
            && (d < 1.28 || dir.dot(forward(body.yaw)) > d * 0.16)
            && self
                .map
                .unobstructed(body.pos, q, self.view.gate, self.view.doors, 1.45)
    }
    pub(super) fn reach(&self, who: Actor, item: Actor) -> bool {
        harbor::reachable(self.map, self.view, who, item, 0.98)
    }
}

impl Mind {
    pub(super) fn next_goal(&mut self, r: Resident, scene: &Scene<'_>) -> usize {
        let v = scene.view;
        let id = r.id as usize;
        let trade = Trade::for_id(id);
        let home = HOMES + id;
        if v.clock >= DUSK && self.load.is_none() {
            return home;
        }
        if let Some(bundle) = self.load {
            return bundle.destination as usize;
        }
        if self.hunger > 85 * HZ as u16
            && self.goal != INN as u8
            && self.since[INN] > 23 * HZ as u16
        {
            return INN;
        }
        let mut best = f32::NEG_INFINITY;
        let mut target = home;
        self.random = stream(self.random, 392);
        for &q in trade.workplaces {
            if q == self.goal as usize {
                continue;
            }
            let dist = r.body.pos.dist(scene.streets.destination(q));
            let observed = self.observed[q];
            let stocked = match q {
                GARDEN | MILL | MARKET if observed != u8::MAX && observed > 0 => 8.,
                GARDEN | MILL | MARKET if observed == 0 => -12.,
                _ => 0.,
            };
            let idle = f32::from(self.since[q]) / HZ as f32;
            let anticipation = match q {
                SILL if DUSK.saturating_sub(v.clock) < 90 * HZ => 20.,
                INN => f32::from(self.hunger) / (HZ as f32 * 5.),
                WELL if self.observed[INN] == 0 => 18.,
                _ => 0.,
            };
            // The farther site eventually becomes worthwhile even when
            // someone else took the last there before our previous visit.
            let work = idle * self.interest[q] + stocked + anticipation;
            let effort = dist / trade.pace * (0.5 + f32::from(self.fatigue) / 32000.);
            let score = work - effort;
            if score > best {
                best = score;
                target = q;
            }
        }
        target
    }

    pub(super) fn perceive(
        &mut self,
        r: Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
    ) {
        let v = scene.view;
        let trade = Trade::for_id(r.id as usize);
        let from = r.body.pos;
        let facing = forward(r.body.yaw);
        for (i, pl) in v.players.iter().enumerate() {
            if !pl.online || pl.life != Life::Awake {
                continue;
            }
            let loud = scene.calls[i] || pl.voice >= 68;
            if loud
                && from.dist(pl.body.pos) < 9.
                && scene
                    .map
                    .unobstructed(from, pl.body.pos, v.gate, v.doors, 1.4)
                && (self.last_alarm == 0 || v.tick >= self.last_alarm + HZ as u64 * 2)
            {
                self.attention = pl.body.pos;
                self.glance = 34 + (self.random % 19) as u16;
                self.interrupted = (r.job == Job::Tend).then_some(from);
                self.cooldown = v.tick + u64::from(10 * HZ);
                self.last_alarm = v.tick;
                self.alarmed = true;
                return;
            }
        }
        // Stagger longer-range perception. Only a call needs same-tick
        // hearing. No global treasure notification or arrival signal.
        if !(v.tick + u64::from(r.id) * 3).is_multiple_of(7) {
            return;
        }
        if self.load.is_none()
            && trade.appetite >= 4
            && v.clock < DUSK
            && !v.won
            && !v.wipe
            && v.cargo.item.alive
            && v.cargo.grip == harbor::Grip::Free
            && v.tick >= self.caution
            && scene.seen(r.body, v.cargo.item.pos, trade.curiosity as f32)
            && scene.streets.clear(v.cargo.item.pos)
        {
            self.last_object = Some((v.cargo.item.pos, v.tick));
        }
        if self.glance > 0 || v.tick < self.cooldown || self.last_object.is_some() {
            return;
        }
        let people = v
            .players
            .iter()
            .filter(|pl| pl.online && pl.life == Life::Awake)
            .map(|pl| pl.body.pos)
            .chain(
                others
                    .iter()
                    .filter(|other| other.id != r.id && other.body.alive)
                    .map(|other| other.body.pos),
            );
        let range = (2.1 + f32::from(trade.curiosity) * 0.15).min(3.75);
        let candidate = people
            .filter(|&pos| {
                let d = pos - from;
                d.len() > 0.16 && facing.dot(d) > -0.18 && scene.seen(r.body, pos, range)
            })
            .min_by(|a, b| a.dist(from).total_cmp(&b.dist(from)));
        if let Some(target) = candidate {
            self.attention = target;
            self.glance = 22 + (self.random % 29) as u16;
            self.alarmed = false;
            self.cooldown = v.tick + u64::from(HZ) * (12 + stream(self.random, 77) % 29);
        }
    }
}
