//! Distance advances the walk. During stance a hoof stays at its surveyed
//! position while the body passes over it. Knees and hocks bend oppositely.
use super::*;
use std::f32::consts::{PI, TAU};

#[derive(Default, Clone, Copy)]
struct Leg {
    start: P,
    end: P,
    time: f32,
    hoof: Vec3,
    top: Vec3,
    knee: Vec3,
    ankle: Vec3,
}

#[derive(Default)]
pub(crate) struct Motion {
    pub(super) district: Option<(u64, u32)>,
    pos: P,
    yaw: f32,
    size: f32,
    pace: f32,
    cycle: f32,
    seconds: f32,
    folded: f32,
    lower: f32,
    alert: f32,
    bleat: f32,
    legs: [Leg; 4],
    body: Transform,
    head: Transform,
    neck: Transform,
    jaw: f32,
}

fn joint(from: Vec3, to: Vec3, size: f32) -> Transform {
    let axis = to - from;
    Transform::from_translation(from)
        .with_scale(v(size, axis.length(), size))
        .with_rotation(Quat::from_rotation_arc(
            Y,
            axis.try_normalize().unwrap_or(Y),
        ))
}

fn hoof_site(k: usize) -> P {
    p(
        if k % 2 == 0 { -0.13 } else { 0.13 },
        if k < 2 { 0.265 } else { -0.28 },
    )
}

fn floor(seed: u64, q: P) -> f32 {
    region::height(seed, q.x, q.z)
}

impl Leg {
    fn fit(&mut self, body: Transform, k: usize, facing: Vec3, size: f32) {
        let side = hoof_site(k);
        self.top = body.transform_point(at(side, -0.02));
        self.ankle = self.hoof + Y * (0.072 * size);
        let axis = self.ankle - self.top;
        let line = axis.normalize_or_zero();
        let bend = (facing - line * facing.dot(line)).normalize_or_zero();
        let reach = size * if k < 2 { 0.514 } else { 0.546 };
        let flex = (reach * reach - axis.length_squared()).max(0.).sqrt() * 0.5;
        self.knee = self.top + axis * 0.5 + bend * if k < 2 { flex } else { -flex };
    }
}

impl Motion {
    fn plant(&mut self, seed: u64, forward: P, dt: f32, reset: bool) {
        let right = p(forward.z, -forward.x);
        for (k, leg) in self.legs.iter_mut().enumerate() {
            let anchor = hoof_site(k);
            let neutral = self.pos
                + (right * anchor.x + forward * anchor.z * (1. - 0.48 * self.folded)) * self.size;
            let phase = (self.cycle + [0.75, 0.25, 0., 0.5][k]).fract();
            if reset {
                leg.end = neutral;
                leg.start = neutral;
                leg.time = 1.;
            } else if leg.time >= 1. {
                let lag = leg.end.dist(neutral);
                let stride = self.pace.min(1.);
                if lag > 0.255 * self.size
                    || (lag > 0.055 && phase < 0.3 && stride > 0.1)
                    || (lag > 0.105 && stride <= 0.1)
                {
                    leg.time = 0.;
                    leg.start = leg.end;
                    leg.end = neutral + forward * (0.182 * self.size * stride);
                }
            }
            leg.time = (leg.time + dt * (4.8 + 2.6 * self.pace)).min(1.);
            let s = leg.time * leg.time * (3. - 2. * leg.time);
            let q = leg.start + (leg.end - leg.start) * s;
            let lift = leg.time * (1. - leg.time) * 0.335 * self.size;
            leg.hoof = at(q, floor(seed, q) + lift);
        }
    }

    pub(super) fn update(
        &mut self,
        i: usize,
        sheep: Sheep,
        dt: f32,
        seed: u64,
        view: &wire::View,
        grams: u16,
    ) {
        let district = Some((seed, view.run));
        let reset = self.district != district || self.pos.dist(sheep.pos) > 2.;
        if reset {
            *self = Self {
                district,
                pos: sheep.pos,
                yaw: sheep.yaw,
                size: SIZE[i],
                seconds: view.tick as f32 / HZ as f32 + i as f32 * 3.719,
                cycle: 0.31 * i as f32,
                ..default()
            };
        }
        let dt = dt.clamp(0.0001, 0.12);
        let follow = |rate: f32| if reset { 1. } else { 1. - (-rate * dt).exp() };
        let step = (sheep.pos - self.pos) * follow(20.);
        self.pos = self.pos + step;
        let turn = (sheep.yaw - self.yaw + PI).rem_euclid(TAU) - PI;
        self.yaw = (self.yaw + follow(15.) * turn).rem_euclid(TAU);
        self.seconds += dt;
        self.pace += (step.len() / dt - self.pace) * follow(11.);
        self.cycle = (self.cycle + step.len() / (0.715 * self.size)).fract();
        let blend = |a: &mut f32, on: bool, rate: f32| {
            *a += (u8::from(on) as f32 - *a) * follow(rate);
        };
        blend(&mut self.folded, sheep.pose == Pose::Rest, 4.3);
        blend(
            &mut self.lower,
            matches!(sheep.pose, Pose::Graze | Pose::Drink),
            10.,
        );
        blend(
            &mut self.alert,
            matches!(sheep.pose, Pose::Alert | Pose::Bleat),
            9.,
        );
        blend(&mut self.bleat, sheep.pose == Pose::Bleat, 17.);
        let ahead = forward(self.yaw);
        let right = p(ahead.z, -ahead.x);
        self.plant(seed, ahead, dt, reset);
        let h = |q: P| floor(seed, self.pos + q * self.size);
        let incline = (h(ahead * 0.26) - h(ahead * -0.26)).atan2(0.52 * self.size);
        let roll = (h(right * 0.13) - h(right * -0.13)).atan2(0.26 * self.size);
        let heading = Quat::from_rotation_y(-self.yaw);
        let beat = self.cycle * TAU;
        let swing = self.pace.min(1.);
        let rise = self.size
            * (0.565 - 0.292 * self.folded
                + 0.015 * swing * (2. * beat).sin()
                + 0.006 * (3.25 * self.seconds).sin());
        self.body = Transform::from_translation(at(self.pos, floor(seed, self.pos) + rise))
            .with_scale(Vec3::splat(self.size))
            .with_rotation(
                heading
                    * Quat::from_rotation_x(incline - self.lower * 0.099)
                    * Quat::from_rotation_z(roll + 0.028 * swing * beat.cos()),
            );
        let facing = at(ahead, 0.);
        for (k, leg) in self.legs.iter_mut().enumerate() {
            leg.fit(self.body, k, facing, self.size);
        }
        let glance = 0.17 * (self.seconds * 1.7).sin() * (1. - self.lower) * (1. - swing);
        let nod = 0.035 * (beat * 2.).sin() * swing - 0.18 * self.folded;
        let mut snout = self.pos + ahead * (0.565 * self.size);
        let mut level = floor(seed, snout) + 0.027;
        let f = husbandry::site(seed);
        let rack = survey::manger(f.shelter, f.outward);
        let mut pitch = -0.98;
        if self.pos.dist(f.drink) < 0.19 {
            snout = f.water;
            level = f.water_y + 0.012;
            pitch = -0.73;
        } else if self.pos.dist(rack) <= survey::FEED_REACH + 0.02 {
            snout = rack + (self.pos - rack).unit() * 0.293;
            level = floor(seed, rack) + shelter::feed_height(grams) + 0.055;
            pitch = -0.66;
        }
        let mouth = v(0., -0.07, -0.212);
        let down = heading * Quat::from_rotation_x(pitch);
        let up = heading
            * Quat::from_rotation_y(glance)
            * Quat::from_rotation_x(incline + nod + self.bleat * 0.23);
        let rest = self
            .body
            .transform_point(v(0., 0.235 + self.alert * 0.095, -0.448));
        let aim = at(snout, level) - down * mouth * self.size;
        self.head = Transform::from_translation(rest.lerp(aim, self.lower))
            .with_rotation(up.slerp(down, self.lower))
            .with_scale(Vec3::splat(self.size));
        let shoulder = self.body.transform_point(v(0., 0.041, -0.24));
        self.neck = joint(shoulder, self.head.translation, self.size);
        self.jaw = self.bleat * 0.34 + self.lower * (0.05 + 0.045 * (16. * self.seconds).cos());
    }

    pub(super) fn pose(&self, part: Part) -> Transform {
        match part {
            Part::Fleece => self.body,
            Part::Face => self.head,
            Part::Neck => self.neck,
            Part::Ear(s) => {
                let flick = ((self.seconds * 3.1 + s).sin().max(0.)).powi(22);
                self.head
                    * Transform::from_xyz(s * 0.087, 0.076, 0.03).with_rotation(
                        Quat::from_rotation_z(
                            s * (0.43 * self.alert + flick * 0.35 - 0.2 * self.folded),
                        ),
                    )
            }
            Part::Jaw => {
                self.head
                    * Transform::from_xyz(0., -0.041, -0.078)
                        .with_rotation(Quat::from_rotation_x(-self.jaw))
            }
            Part::Tail => {
                self.body
                    * Transform::from_xyz(0., 0.054, 0.426)
                        .with_rotation(Quat::from_rotation_z(0.17 * (self.seconds * 6.65).sin()))
            }
            Part::Upper(k) => joint(self.legs[k].top, self.legs[k].knee, self.size),
            Part::Lower(k) => joint(self.legs[k].knee, self.legs[k].ankle, self.size),
            Part::Hoof(k) => Transform::from_translation(self.legs[k].hoof)
                .with_rotation(Quat::from_rotation_y(-self.yaw))
                .with_scale(Vec3::splat(self.size)),
        }
    }
}

#[test]
fn eating_tracks_the_actual_hay_level_inside_the_rim() {
    let seed = *worlds::installed().last().unwrap();
    let f = husbandry::site(seed);
    let rack = survey::manger(f.shelter, f.outward);
    let pos = survey::feeding_place(f.shelter, f.outward);
    let sheep = Sheep {
        pos,
        yaw: (rack - pos).yaw(),
        pose: Pose::Graze,
    };
    let mut gait = Motion::default();
    let view = wire::View::default();
    let mut previous = f32::NEG_INFINITY;
    for grams in [10, 800, survey::MANGER_GRAMS] {
        gait.update(0, sheep, 1. / 60., seed, &view, grams);
        let lip = gait.head.transform_point(v(0., -0.07, -0.212));
        assert!(lip.y > previous);
        assert!(p(lip.x, -lip.z).dist(rack) < survey::MANGER_RADIUS);
        previous = lip.y;
    }
}

#[test]
fn hoof_plants_and_lowered_muzzle_use_the_actual_support() {
    let seed = worlds::id(0);
    let f = husbandry::site(seed);
    let mut sheep = Sheep {
        pos: f.drink,
        yaw: (f.water - f.drink).yaw(),
        pose: Pose::Drink,
    };
    for i in 0..COUNT {
        let mut gait = Motion::default();
        let view = wire::View::default();
        sheep.pose = Pose::Drink;
        gait.update(i, sheep, 1. / 60., seed, &view, 0);
        let lip = gait.head.transform_point(v(0., -0.07, -0.212));
        assert!(lip.distance(at(f.water, f.water_y + 0.012)) < 0.001);
        for (k, leg) in gait.legs.iter().enumerate() {
            assert!((leg.hoof.y - floor(seed, leg.end)).abs() < 0.001);
            assert!(
                gait.pose(Part::Lower(k))
                    .transform_point(Y)
                    .distance(leg.ankle)
                    < 0.001
            );
        }
        let plants = gait.legs.map(|leg| leg.hoof);
        let standing = gait.body.translation.y;
        for _ in 0..60 {
            gait.update(i, sheep, 1. / 60., seed, &view, 0);
        }
        assert_eq!(plants, gait.legs.map(|leg| leg.hoof));
        sheep.pose = Pose::Rest;
        for _ in 0..90 {
            gait.update(i, sheep, 1. / 60., seed, &view, 0);
        }
        assert!(gait.body.translation.y < standing - 0.2);
        for part in parts() {
            let tr = gait.pose(part);
            assert!(tr.translation.is_finite() && tr.rotation.is_finite());
        }
    }
}
