//! Steering with acceleration and limited turn rate, driven by the
//! destination field and neighbours in the previous resolved frame.
//! https://www.red3d.com/cwr/steer/gdc99/
use super::*;

pub(super) fn face(person: &mut Resident, aim: P, radians_per_s: f32) -> f32 {
    let d = aim - person.body.pos;
    if d.len() < 0.01 {
        return 0.;
    }
    let turn = (d.yaw() - person.body.yaw + std::f32::consts::PI).rem_euclid(std::f32::consts::TAU)
        - std::f32::consts::PI;
    let limit = radians_per_s / HZ as f32;
    person.body.yaw =
        (person.body.yaw + turn.clamp(-limit, limit)).rem_euclid(std::f32::consts::TAU);
    turn.abs()
}

pub(super) fn traverse(streets: Streets<'_>, map: &Layout, a: P, b: P) -> bool {
    if !streets.clear(b) {
        return false;
    }
    if map.blocks.iter().any(|block| block.contains(b, 0.265)) {
        return false;
    }
    let floor = port::floor(map.seed, a);
    let rise = (port::floor(map.seed, b) - floor).abs();
    // A short curb or a plank is a finite step, even as dt tends to zero.
    // Match the survey's admissible rise at the pier boundary.
    rise <= 0.28 + a.dist(b) * 0.85
}

impl Mind {
    pub(super) fn stride(
        &mut self,
        person: &mut Resident,
        others: &[Resident; RESIDENTS],
        scene: &Scene<'_>,
        toward: P,
        arrival: f32,
    ) {
        let here = person.body.pos;
        let trade = Trade::for_id(person.id as usize);
        let heading = (toward - here).unit();
        let mut steer = heading;
        let mut speed = 1.0_f32;
        let near = others
            .iter()
            .filter(|other| other.body.alive && other.id != person.id)
            .map(|other| other.body.pos)
            .chain(
                scene
                    .view
                    .players
                    .iter()
                    .filter(|p| p.online && p.body.alive)
                    .map(|p| p.body.pos),
            );
        for q in near {
            let d = q - here;
            let range = d.len();
            if !(0.001..1.7).contains(&range) || d.dot(heading) < -0.2 {
                continue;
            }
            // Yield a little to the right when meeting head-on. Passing
            // people choose opposite sides without sharing reservations.
            let side = p(heading.z, -heading.x);
            let across = d.dot(side);
            let weight = (1. - across.abs() / 0.79).max(0.) * (1.7 - range);
            let avoid = if across > 0.08 { -1. } else { 1. };
            steer = steer + side * (avoid * weight * 1.22) - d.unit() * (0.79 - range).max(0.);
            if across.abs() < 0.45 && d.dot(heading) > 0. {
                // Follow the closest person's speed. Multiplying every
                // bystander's brake would almost freeze a busy doorway.
                speed = speed.min(((range - 0.43) * 1.3).clamp(0.22, 1.));
            }
        }
        let streets = scene.streets;
        let yield_to_goal=(arrival*1.6).min(1.);
        steer=heading+ (steer-heading)*yield_to_goal;
        if self.blocked>HZ as u16/2 {
            steer=heading;
        }
        let lead = steer.unit();
        if !traverse(streets, scene.map, here, here + lead * 0.24) {
            steer = heading;
        }
        let turn = face(person, here + steer, 4.35);
        let burden = 1. / (1. + f32::from(person.load_kg) * 0.026);
        let desired = (trade.pace * speed * burden * self.tempo).min((arrival * 3.2).max(0.))
            * ((1.45 - turn) * 1.15).clamp(0., 1.);
        let dt = 1. / HZ as f32;
        self.speed += (desired - self.speed).clamp(-3.5 * dt, 2.35 * dt);
        let direction = forward(person.body.yaw);
        let travel = self.speed * dt;
        let mut next = here + direction * travel;
        if !traverse(streets, scene.map, here, next) {
            // A grid corner can make the curve too wide. Reduce the
            // look-ahead and follow the local cell connection.
            let cell = cell(here);
            let inner = cell.map(|i| position(streets.next(i, self.goal as usize, 1))).unwrap_or(here);
            next = here + (inner - here).unit() * travel;
            if !traverse(streets, scene.map, here, next) {
                // At a step edge the certified crossing joins sample centres.
                // An offset approach can exceed the tread height. Move along
                // the lip toward the centre before trying to step off.
                let align=cell.map(position).unwrap_or(here)-here;
                next=here+align.unit()*travel.min(align.len());
                if !traverse(streets,scene.map,here,next) {
                    next=here;
                }
            }
        }
        let moved = next.dist(here);
        let level = port::floor(scene.map.seed, next);
        let walked = moved.hypot(level - person.body.y);
        person.body.pos = next;
        person.body.y = level;
        person.body.moving = moved > 0.003;
        if person.job != Job::Walk {
            person.phase = self.cycle;
            person.job = Job::Walk;
        }
        self.cycle = (self.cycle + walked / (trade.stride * burden)).fract();
        person.phase = self.cycle;
        if moved < 0.002 {
            self.blocked = self.blocked.saturating_add(1);
        } else {
            self.blocked = 0;
        }
    }
}
