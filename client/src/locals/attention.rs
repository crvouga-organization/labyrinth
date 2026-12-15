//! Brief involuntary glances at nearby wingbeats. The authority supplies
//! birds and work, clients only choose where to point the eyes and chin.
//! Eye lead and partial head alignment follow Andrist et al. (2012)
//! https://graphics.cs.wisc.edu/Papers/2012/APMG12a/
use super::*;

#[derive(Default)]
pub(super) struct Glance {
    bird: Option<usize>,
    next: u64,
    until: u64,
    pub(super) chin: Vec2,
    pub(super) eyes: Vec2,
    pub(super) weight: f32,
}

impl Glance {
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
                && map.clear(body.pos, b.pos, view.gate)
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
        let target = self.bird.map_or(Vec2::ZERO, |id| {
            let d = direction(&birds[id]);
            Vec2::new(
                (-d.x).atan2(-d.z).clamp(-1.06, 1.06),
                d.y.atan2(d.x.hypot(d.z)).clamp(-0.63, 0.61),
            )
        });
        let ease = 9. + (wire::stream(map.seed, who as u64 + 743) % 8) as f32;
        let follow = 1. - (-ease * dt).exp();
        self.eyes = self.eyes.lerp(target, 1. - (-37. * dt).exp());
        self.chin = self.chin.lerp(target * 0.79, follow);
        self.weight += (f32::from(self.bird.is_some()) - self.weight) * follow;
    }
}

#[cfg(test)]
mod tests {
    use super::*;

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
        worker.body.pos = village(0., -8.);
        worker.body.y = ground(worker.body.pos.x, worker.body.pos.z);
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
