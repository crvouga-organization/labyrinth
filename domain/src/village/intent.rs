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
    /// Check the same hand-height line as harbor::reachable. Sight tests
    /// sample between the endpoints, so also check the place the load rests.
    pub(super) fn counter_clear(&self, from: P, at: P) -> bool {
        const HAND_HEIGHT: f32 = 0.70;
        self.map.visible(from, at, self.view, HAND_HEIGHT)
            && !self.map.blocks.iter().any(|b| {
                b.contains(at, 0.) && b.top >= port::floor(self.map.seed, at) + HAND_HEIGHT
            })
    }

    /// Recognise an incoming basket by its motion and the carrier's work
    /// at this counter. The contents and intended destination stay private.
    pub(super) fn incoming(
        &self,
        shopper: Resident,
        counter: P,
        people: &[Resident; RESIDENTS],
    ) -> Option<P> {
        people
            .iter()
            .filter(|other| other.body.alive && other.id != shopper.id && other.load_kg > 0)
            .filter(|other| {
                let d = counter - other.body.pos;
                let approaching =
                    other.body.moving && d.dot(forward(other.body.yaw)) > d.len() * 0.82;
                let setting_down = other.job == Job::Tend && d.len() <= super::REACH;
                (approaching || setting_down) && self.seen(shopper.body, other.body.pos, 2.8)
            })
            .map(|other| other.body.pos)
            .min_by(|a, b| a.dist(counter).total_cmp(&b.dist(counter)))
    }

    fn seen(&self, body: Actor, q: P, distance: f32) -> bool {
        let dir = q - body.pos;
        let d = dir.len();
        d < distance
            && (d < 1.28 || dir.dot(forward(body.yaw)) > d * 0.16)
            && self.map.visible(body.pos, q, self.view, 1.45)
    }
    pub(super) fn reach(&self, who: Actor, item: Actor) -> bool {
        harbor::reachable(self.map, self.view, who, item, 0.98)
    }
}

impl Mind {
    pub(super) fn next_goal(&mut self, r: Resident, scene: &Scene<'_>) -> usize {
        let v = scene.view;
        let id = r.id as usize;
        let trade = Trade::at(scene.streets, id);
        let home = HOMES + id;
        if self.trip == Some(haul::Trip::Leaving) {
            return SILL;
        }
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
        let trade = Trade::at(scene.streets, r.id as usize);
        let from = r.body.pos;
        let facing = forward(r.body.yaw);
        for (i, pl) in v.players.iter().enumerate() {
            if !pl.online || pl.life != Life::Awake {
                continue;
            }
            let loud = scene.calls[i] || pl.voice >= 68;
            if loud
                && from.dist(pl.body.pos) < 9.
                && scene.map.visible(from, pl.body.pos, v, 1.4)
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
        if self.glance > 0 {
            // Follow a face across the court while we turn. The previous
            // sighting only identifies someone within one tick's walk of it.
            // End the exchange when they have gone out of view.
            let visitors = v
                .players
                .iter()
                .filter(|pl| pl.online && pl.life == Life::Awake)
                .map(|pl| pl.body.pos);
            let neighbours = others
                .iter()
                .filter(|q| !self.alarmed && q.id != r.id && q.body.alive)
                .map(|q| q.body.pos);
            let partner = visitors
                .chain(neighbours)
                .filter(|&p| p.dist(self.attention) < 0.25)
                .min_by(|a, b| a.dist(self.attention).total_cmp(&b.dist(self.attention)));
            if let Some(pos) = partner
                && scene.map.visible(from, pos, v, 1.4)
            {
                self.attention = pos;
            } else if !self.alarmed {
                self.glance = self.glance.min(5);
            }
            return;
        }
        // Stagger longer-range perception. Only a call needs same-tick
        // hearing. No global treasure notification or arrival signal.
        if !(v.tick + u64::from(r.id) * 3).is_multiple_of(7) {
            return;
        }
        if self.load.is_none()
            && self.trip.is_none()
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
        if v.tick < self.cooldown || self.last_object.is_some() {
            return;
        }
        // A wave addressed to this person can interrupt work. Otherwise
        // hands stay busy and a passing neighbour must make eye contact.
        let busy = r.job == Job::Tend || self.load.is_some();
        let visitors = v
            .players
            .iter()
            .filter(|pl| pl.online && pl.life == Life::Awake)
            .map(|pl| (pl.body, false));
        let neighbours = others
            .iter()
            .filter(|q| q.id != r.id && q.body.alive && q.job != Job::Startled)
            .map(|q| (q.body, q.job == Job::Greet));
        let range = (2.1 + f32::from(trade.curiosity) * 0.15).min(3.75);
        let candidate = visitors
            .chain(neighbours)
            .filter(|&(body, waving)| {
                let d = body.pos - from;
                let dist = d.len();
                if dist < 0.62 || dist > range || busy && !waving || facing.dot(d) < 0.24 * dist {
                    return false;
                }
                let gaze = -forward(body.yaw).dot(d) / dist;
                gaze > if waving { 0.85 } else { 0.38 } && scene.seen(r.body, body.pos, range)
            })
            .min_by(|(a, reply_a), (b, reply_b)| {
                reply_b
                    .cmp(reply_a)
                    .then(a.pos.dist(from).total_cmp(&b.pos.dist(from)))
            });
        if let Some((target, replying)) = candidate {
            self.attention = target.pos;
            self.glance = if replying { 18 } else { 28 } + (self.random % 22) as u16;
            self.alarmed = false;
            self.cooldown = v.tick + u64::from(HZ) * (12 + stream(self.random, 77) % 29);
        }
    }
}
