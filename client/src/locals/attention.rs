//! A face in a greeting or a wingbeat close enough to catch the eye.
//! The authority supplies the action. These cues affect only the pose.
//! Eye lead and partial head alignment follow Andrist et al. (2012)
//! https://graphics.cs.wisc.edu/Papers/2012/APMG12a/
use super::*;

#[derive(Default)]
pub(super) struct Glance {
    bird: Option<usize>,
    partner: Option<Vec3>,
    next_look: u64,
    next: u64,
    until: u64,
    pub(super) chin: Vec2,
    pub(super) eyes: Vec2,
    pub(super) weight: f32,
}

impl Glance {
    /// The authority turns toward its addressee. Recover eye contact from
    /// that heading and visible faces, without sending private intentions.
    pub(super) fn social(&mut self, r: &Resident, game: &Game, heights: &[f32; RESIDENTS]) {
        if r.job != Job::Greet {
            self.partner = None;
            self.next_look = 0;
            return;
        }
        if game.view.tick < self.next_look {
            return;
        }
        self.next_look = game.view.tick + 3;
        self.partner = addressee(r, &game.residents, heights, &game.map, &game.view);
    }

    pub(super) fn update(
        &mut self,
        resident: &Resident,
        root: &Transform,
        birds: &[Bird; BIRDS],
        map: &Layout,
        view: &View,
        dt: f32,
    ) {
        let tick = view.tick;
        let who = resident.id as usize;
        let body = resident.body;
        let eye = root.transform_point(Y * 1.54);
        let direction = |b: &Bird| root.rotation.inverse() * (at(b.pos, b.y) - eye);
        let visible = |b: &Bird| {
            let d = direction(b);
            b.airborne
                && d.length_squared() < 16.
                && -d.z > 0.18 * d.x.abs()
                && map.visible(body.pos, b.pos, view, root.scale.y * 1.54)
        };
        // A greeting takes priority. Keep following the first bird through
        // the flock, then let attention return to the original task.
        if !matches!(resident.job, Job::Walk | Job::Tend) {
            self.bird = None;
        } else if tick >= self.next {
            self.bird = birds
                .iter()
                .enumerate()
                .filter(|(_, b)| {
                    b.climb > 1.4 && direction(b).length_squared() < 6.25 && visible(b)
                })
                .min_by(|(_, a), (_, b)| {
                    direction(a)
                        .length_squared()
                        .total_cmp(&direction(b).length_squared())
                })
                .map(|(id, _)| id);
            if self.bird.is_some() {
                self.until = tick + 21 + wire::stream(map.seed, who as u64 + 218) % 17;
                self.next = self.until + 4 * HZ as u64;
            }
        }
        self.bird = self
            .bird
            .filter(|&id| tick < self.until && visible(&birds[id]));
        let face = self.partner.map(|p| root.rotation.inverse() * (p - eye));
        let aim = face.or_else(|| self.bird.map(|id| direction(&birds[id])));
        let target = aim.map_or(Vec2::ZERO, |d| {
            Vec2::new(
                (-d.x).atan2(-d.z).clamp(-1.06, 1.06),
                d.y.atan2(d.x.hypot(d.z)).clamp(-0.63, 0.61),
            )
        });
        let ease = 9. + (wire::stream(map.seed, who as u64 + 743) % 8) as f32;
        let follow = 1. - (-ease * dt).exp();
        self.eyes = self.eyes.lerp(target, 1. - (-37. * dt).exp());
        self.chin = self.chin.lerp(target * 0.79, follow);
        self.weight += (f32::from(aim.is_some()) - self.weight) * follow;
    }
}

fn addressee(
    speaker: &Resident,
    neighbors: &[Resident; RESIDENTS],
    heights: &[f32; RESIDENTS],
    map: &Layout,
    view: &View,
) -> Option<Vec3> {
    let mut best = f32::INFINITY;
    let mut aim = None;
    let facing = forward(speaker.body.yaw);
    let mut consider = |body: Actor, height: f32| {
        let d = body.pos - speaker.body.pos;
        let range = d.len();
        if !body.alive || !(0.24..=3.5).contains(&range) || d.dot(facing) < 0.53 * range {
            return;
        }
        let score = (1. - d.dot(facing) / range) * 8. + range;
        let sight = heights[speaker.id as usize].min(height);
        if score < best && map.visible(speaker.body.pos, body.pos, view, sight) {
            best = score;
            aim = Some(at(body.pos, body.y + height));
        }
    };
    for (other, height) in neighbors.iter().zip(heights) {
        if other.id != speaker.id && other.job == Job::Greet {
            consider(other.body, *height);
        }
    }
    for player in &view.players {
        if player.online && matches!(player.life, Life::Awake | Life::Down) {
            let eye = if player.life == Life::Down { 0.56 } else { 1.6 };
            consider(player.body, eye);
        }
    }
    aim
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn a_greeting_tracks_the_receivers_actual_eyes_and_respects_occlusion() {
        let mut heights = [1.54; RESIDENTS];
        heights[1] = 1.39;
        let mut workers = [Resident::default(); RESIDENTS];
        let mut map = Layout::default();
        let mut view = View::default();
        let start = wire::terrain::town::stall(0);
        for i in 0..2 {
            let pos = start + p(0., i as f32 * 1.6);
            workers[i] = Resident {
                id: i as u8,
                job: Job::Greet,
                body: Actor {
                    alive: true,
                    pos,
                    y: wire::port::floor(0, pos),
                    yaw: i as f32 * PI,
                    ..default()
                },
                ..default()
            };
        }
        let target = workers[1].body;
        let partner =
            |map: &Layout, view: &View| addressee(&workers[0], &workers, &heights, map, view);
        assert_eq!(
            partner(&map, &view),
            Some(at(target.pos, target.y + heights[1]))
        );
        map.blocks.push(Block {
            center: start + p(0., 0.87),
            half: p(0.16, 0.12),
            top: target.y + 3.,
        });
        assert_eq!(partner(&map, &view), None);
        view.players[0].body = Actor {
            pos: start + p(0., -0.5),
            ..target
        };
        view.players[0].online = true;
        assert_eq!(partner(&map, &view), None);
        view.players[0].body.pos = start + p(0., 0.6);
        assert_eq!(
            partner(&map, &view),
            Some(at(view.players[0].body.pos, target.y + 1.6))
        );
        view.players[0].online = false;
        assert_eq!(partner(&map, &view), None);
    }

    #[test]
    fn one_takeoff_turns_the_eyes_before_the_chin_and_a_greeting_recalls_both() {
        let mut flock = [Bird::default(); BIRDS];
        let mut worker = Resident {
            job: Job::Tend,
            ..default()
        };
        let mut map = Layout::default();
        let mut view = View::default();
        worker.body.alive = true;
        worker.body.pos = wire::terrain::town::stall(0);
        worker.body.y = wire::port::floor(0, worker.body.pos);
        let root = Transform::from_translation(at(worker.body.pos, worker.body.y));
        flock[2] = Bird {
            pos: worker.body.pos + p(1., 1.),
            y: worker.body.y + 1.,
            airborne: true,
            climb: 3.,
            ..default()
        };
        let mut glance = Glance::default();
        map.blocks.push(Block {
            center: worker.body.pos + p(0.5, 0.5),
            half: p(0.15, 0.15),
            top: worker.body.y + 5.,
        });
        glance.update(&worker, &root, &flock, &map, &view, 1. / 30.);
        assert_eq!(glance.bird, None);
        map.blocks.clear();
        view.tick = 1;
        glance.update(&worker, &root, &flock, &map, &view, 1. / 30.);
        assert!(glance.eyes.x < glance.chin.x && glance.chin.x < 0.);
        assert!(glance.chin.y < 0.);
        flock[1] = Bird {
            pos: worker.body.pos + p(-0.5, 0.6),
            ..flock[2]
        };
        flock[2].y += 1.5;
        for tick in 2..14 {
            view.tick = tick;
            glance.update(&worker, &root, &flock, &map, &view, 1. / 30.);
        }
        assert_eq!(glance.bird, Some(2));
        assert!(glance.chin.y > 0.35);
        worker.job = Job::Greet;
        for tick in 14..33 {
            view.tick = tick;
            glance.update(&worker, &root, &flock, &map, &view, 1. / 30.);
        }
        assert!(glance.bird.is_none() && glance.weight < 0.005 && glance.eyes.length() < 0.005);
    }
}
