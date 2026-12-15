//! Steering with acceleration and limited turn rate, driven by the
//! destination field and neighbours in the previous resolved frame.
//! https://www.red3d.com/cwr/steer/gdc99/
use super::*;

// A 53 cm footprint matches the clearance of the street survey. Leave a
// little room for elbows, more for a laden basket swinging beside the hip.
pub(super) const RADIUS: f32 = 0.265;
pub(super) const SPACE: f32 = 2. * RADIUS + 0.06;
pub(super) const LOAD_MARGIN: f32 = 0.05;

fn neighbours<'a>(
    person: Resident,
    others: &'a [Resident; RESIDENTS],
    scene: &'a Scene<'_>,
) -> impl Iterator<Item = (P, f32, Actor)> + 'a {
    let workers = others
        .iter()
        .filter(move |q| q.id != person.id && q.body.alive)
        .map(|q| (q.body, if q.load_kg > 0 { LOAD_MARGIN } else { 0. }));
    let visitors = scene
        .view
        .players
        .iter()
        .filter(|q| q.online && q.body.alive)
        .map(|q| (q.body, 0.07));
    let space = if person.load_kg > 0 {
        SPACE + LOAD_MARGIN
    } else {
        SPACE
    };
    workers.chain(visitors).filter_map(move |(body, extra)| {
        let d = body.pos - person.body.pos;
        if d.dot(d) > 4. || (body.y - person.body.y).abs() > 1.7 {
            return None;
        }
        Some((d, space + extra, body))
    })
}

/// Each pedestrian can use at most half the remaining space along the
/// line of centres this tick. Both can slide along that line's tangent.
/// Everyone uses the same resolved frame, so walking order never grants
/// priority. A player or an old save may already be inside the clearance.
pub(super) fn room(
    person: Resident,
    others: &[Resident; RESIDENTS],
    scene: &Scene<'_>,
    step: P,
) -> P {
    let mut scale = 1_f32;
    for (d, space, _) in neighbours(person, others, scene) {
        let closing = step.dot(d);
        if closing > 0. {
            let range = d.len();
            scale = scale.min(0.5 * range * (range - space).max(0.) / closing);
        }
    }
    step * scale
}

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
    if map.blocks.iter().any(|block| block.contains(b, RADIUS)) {
        return false;
    }
    let supplier = commerce::site(map.seed);
    if (supplier.point.x - b.x).abs() < 2.
        && (supplier.point.z - b.z).abs() < 2.
        && supplier
            .counter()
            .is_some_and(|table| table.blocks(a, b, RADIUS))
    {
        return false;
    }
    let floor = port::floor(map.seed, a);
    let rise = (port::floor(map.seed, b) - floor).abs();
    // A short curb or a plank is a finite step, even as dt tends to zero.
    // Match the survey's admissible rise at the pier boundary.
    rise <= 0.28 + a.dist(b) * 0.85
}

/// Yielding to someone can put a worker on the opposite side of a table
/// from the one surveyed. Rejoin the same street by the shorter clear rim.
/// Only the four corners of the encountered table need to be considered.
pub(super) fn street_aim(scene: &Scene<'_>, at: P, goal: usize) -> P {
    let paths = scene.streets;
    let lead = paths.lead(at, goal).unwrap_or(at);
    let shop = commerce::site(scene.map.seed);
    if (at.x - shop.point.x).abs() > 5. || (at.z - shop.point.z).abs() > 5. {
        return lead;
    }
    let Some(table) = shop.counter().filter(|t| t.blocks(at, lead, RADIUS)) else {
        return lead;
    };
    let Some(cell) = paths.grid.cell(at) else {
        return lead;
    };
    // A lead on the load itself cannot be reached. Look through the
    // footprint to the first cell beyond it on this errand.
    let mut end = lead;
    let mut i = paths.next(cell, goal, 3);
    for _ in 0..6 {
        if !table.blocks(end, end, RADIUS + LOAD_MARGIN) {
            break;
        }
        i = paths.next(i, goal, 1);
        end = paths.grid.position(i);
    }
    let clear = |a: P, b: P| {
        if table.blocks(a, b, RADIUS) {
            return false;
        }
        let n = (a.dist(b) / (STEP * 0.4)).ceil().max(1.) as usize;
        let stride = (b - a) * (1. / n as f32);
        (0..n).all(|i| {
            let from = a + stride * i as f32;
            traverse(paths, scene.map, from, from + stride)
        })
    };
    if clear(at, end) {
        return end;
    }
    let forward = (shop.stand - shop.point).unit();
    let right = p(forward.z, -forward.x);
    let x = right * (table.half.x + RADIUS + 0.12);
    let z = forward * (table.half.z + RADIUS + 0.12);
    let c = table.center;
    let corners = [c - x - z, c + x - z, c + x + z, c - x + z];
    let mut aim = lead;
    let mut cost = f32::INFINITY;
    for (i, a) in corners.into_iter().enumerate() {
        if !clear(at, a) {
            continue;
        }
        for j in [i, (i + 1) % 4, (i + 3) % 4] {
            let b = corners[j];
            let walk = at.dist(a) + a.dist(b) + b.dist(end);
            if walk < cost && clear(b, end) && (i == j || clear(a, b)) {
                cost = walk;
                aim = if at.dist(a) < 0.085 { b } else { a };
            }
        }
    }
    aim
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
        let trade = Trade::at(scene.streets, person.id as usize);
        let heading = (toward - here).unit();
        let mut steer = heading;
        let mut speed = 1.0_f32;
        let side = p(heading.z, -heading.x);
        let mut strongest = 0_f32;
        for (d, space, body) in neighbours(*person, others, scene) {
            let range = d.len();
            let ahead = d.dot(heading);
            if range < 0.001 || ahead <= 0. {
                continue;
            }
            // Look about half a stride ahead at a crossing. Follow someone
            // going our way. Oncoming walkers both bear right, giving one
            // another room without agreeing on who moves first.
            let direction = if body.moving {
                forward(body.yaw)
            } else {
                P::default()
            };
            let across = d.dot(side);
            let predicted = across + direction.dot(side) * ((range - space) * 0.45).clamp(0., 0.55);
            let width = space + 0.22;
            let overlap = (width - predicted.abs()).max(0.);
            if overlap <= 0. {
                continue;
            }
            let following = direction.dot(heading) > 0.68;
            let urgency = overlap * (2. - range) * if following { 0.38 } else { 1. };
            if urgency > strongest {
                strongest = urgency;
                let pass = if predicted > 0.08 { -1. } else { 1. };
                // Aim along the free tangent when a straight approach
                // would put our shoulder into a stationary worker.
                let tangent = side * (pass * ahead / range) - heading * (pass * across / range);
                let close = (1.2 - (range - space) * 5.).clamp(0., 1.);
                let around = tangent - d * (close * 0.12 / range);
                steer = heading + (around - heading) * (urgency * 1.38).clamp(close, 1.);
            }
            if predicted.abs() < space {
                let gap = (range - space).max(0.);
                speed = speed.min((0.48 + gap * 0.88).min(1.));
            }
        }
        let streets = scene.streets;
        let lead = steer.unit();
        let pass = |q| {
            if let Some(trip) = self.trip
                && trip.on_track()
            {
                return trip.clear(scene, here, q);
            }
            traverse(streets, scene.map, here, q)
        };
        let dt = 1. / HZ as f32;
        let stride = (self.speed + 2.35 * dt) * dt;
        let free = |dir: P, horizon: f32| {
            room(*person, others, scene, dir * horizon).len() >= horizon * 0.85
                && pass(here + dir * stride)
                && pass(here + dir * horizon)
        };
        let facing = forward(person.body.yaw);
        if arrival <= 0. {
            steer = facing;
        } else if self.interrupted == Some(toward) {
            // Retrace the short step away from a call. Looking beyond the
            // work spot would send us circling the person who called out.
            // The final movement still respects occupied space.
            steer = heading;
        } else if !free(lead, 0.16) {
            // A neighbour on one side and a building on the other can
            // rule out both the direct approach and the preferred tangent.
            // Check for room to step around or give way before turning.
            let preference = heading + lead * 0.42 + facing * 0.35 + side * 0.08;
            let mut best = f32::NEG_INFINITY;
            for step in [0.16, 0.055] {
                for i in 0..12 {
                    let axis = forward(i as f32 * std::f32::consts::TAU / 12.);
                    let dir = heading * axis.z + side * axis.x;
                    let score = dir.dot(preference);
                    if score > best && free(dir, step) {
                        best = score;
                        steer = dir;
                    }
                }
                if best.is_finite() {
                    break;
                }
            }
            if !best.is_finite() {
                speed = 0.;
                steer = facing;
            }
        }
        let turn = face(person, here + steer, 4.35);
        let burden = 1. / (1. + f32::from(person.load_kg) * 0.026);
        if self.trip.is_some_and(haul::Trip::on_track) {
            // Horizontal progress shortens on a slope. The climber needs
            // extra effort uphill, the loaded carrier brakes downhill.
            let rise = port::floor(scene.map.seed, here + heading * 0.5) - person.body.y;
            let slope = rise / 0.5;
            speed /= 1_f32.hypot(slope) + slope.max(0.) * 0.45 + (-slope).max(0.) * (1. - burden);
        }
        let desired = (trade.pace * speed * burden * self.tempo).min((arrival * 3.2).max(0.))
            * ((1.45 - turn) * 1.15).clamp(0., 1.);
        self.speed += (desired - self.speed).clamp(-3.5 * dt, 2.35 * dt);
        let direction = forward(person.body.yaw);
        let travel = self.speed * dt;
        let step = |delta: P| here + room(*person, others, scene, delta);
        let mut next = step(direction * travel);
        if !pass(next) && self.trip.is_some_and(haul::Trip::on_track) {
            next = step(heading * travel);
            if !pass(next) {
                next = here;
            }
        } else if !pass(next) {
            // A grid corner can make the curve too wide. Reduce the
            // look-ahead and follow the local cell connection.
            let cell = streets.grid.cell(here);
            let inner = cell
                .map(|i| {
                    streets
                        .grid
                        .position(streets.next(i, self.goal as usize, 1))
                })
                .unwrap_or(here);
            next = step((inner - here).unit() * travel);
            if !traverse(streets, scene.map, here, next) {
                // At a step edge the certified crossing joins sample centres.
                // An offset approach can exceed the tread height. Move along
                // the lip toward the centre before trying to step off.
                let align = cell.map(|i| streets.grid.position(i)).unwrap_or(here) - here;
                next = step(align.unit() * travel.min(align.len()));
                if !traverse(streets, scene.map, here, next) {
                    next = here;
                }
            }
        }
        if (next - here).dot(direction) < 0. {
            next = here;
        }
        let moved = next.dist(here);
        self.speed = self.speed.min(moved * HZ as f32);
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
