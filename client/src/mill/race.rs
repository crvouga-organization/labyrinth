//! The bucket splits the flow. Sheets stay attached at the lip, whitewater
//! travels with the current, detached spray follows gravity. Inspired by
//! Chentanez & Müller (2010) https://matthias-research.github.io/pages/publications/hfFluid.pdf
//! All poses depend on the same clock as the wheel. No particle history.
use super::*;

const G: f32 = 9.81;
const PERIOD: f32 = PITCH / SPEED;
const IMPACT: Vec3 = v(-7.09, POOL.y, 43.61);
// At 260° the 1.91 m paddle enters the pool as the audio impact begins.
// The same shaft carries a bucket beneath the headrace at 140°.
fn bucket(tooth: f32) -> Vec3 {
    let (s, c) = (tooth * PITCH).sin_cos();
    AXLE + v(c * 1.91, s * 1.91, -0.385)
}

#[derive(Component)]
pub(crate) enum Race {
    Curtain(Jet),
    Runlet { jet: Jet, delay: f32 },
    Spume { jet: Jet, delay: f32 },
    Spray { stream: Option<Jet>, delay: f32 },
    Wake,
    Drift(f32),
}

#[derive(Clone, Copy)]
pub(crate) struct Jet {
    upper: bool,
    lane: f32,
    origin: Vec3,
    velocity: Vec3,
    flight: f32,
}

impl Jet {
    fn new(upper: bool, lane: f32) -> Self {
        let (origin, end, down) = if upper {
            (LIP, bucket(7.), 0.)
        } else {
            (bucket(7.), IMPACT, 0.84)
        };
        let flight = ((down * down + 2. * G * (origin.y - end.y)).sqrt() - down) / G;
        let velocity = (end - origin).with_y(0.) / flight - Y * down;
        Self {
            upper,
            lane,
            origin,
            velocity,
            flight,
        }
    }

    // The whole sheet, the white streaks and the foam at its foot use
    // this same local-space profile. Across ranges from -1 to 1.
    fn point(self, across: f32, t: f32) -> Vec3 {
        let time = t * self.flight;
        let fall = time * (self.velocity - Y * (0.5 * G * time));
        let age = if self.upper { t } else { 1. + t };
        let side = X.lerp(v(0.44, 0., 0.91), age.min(1.));
        let fold =
            0.034 * (9. * across + 2.8 * age).sin() + 0.012 * (23. * across - 3. * age).cos();
        fall + side * (0.37 * across) + side.cross(Y) * fold
    }

    fn center(self, t: f32) -> Vec3 {
        self.point(self.lane * (2. / 3.), t)
    }

    // A full bucket pushes water out. The wind carries it sideways as
    // it leaves the rim. Let the landing points fan out independently.
    fn sheet(self, seconds: f32, wind: f32) -> Transform {
        let mut tr = Transform::from_translation(self.origin);
        let beat = TAU * (seconds / PERIOD);
        if self.upper {
            tr.scale.x = 1. + 0.018 * beat.sin();
        } else {
            let bend = 0.01 * self.lane
                + 0.02 * (beat + self.lane * 1.96).sin()
                + 0.01 * (seconds * 8.3 + self.lane).sin();
            tr.rotation = Quat::from_rotation_z(0.019 * wind) * Quat::from_rotation_x(-bend);
        }
        tr
    }
}

// Change the section of the stream from a broad lip to a folded sheet over
// the wheel. Deep green troughs separate the sunlit ridges of the water.
fn curtain(jet: Jet, range: std::ops::Range<usize>) -> Paint {
    let mut b = Paint::default();
    let edge = |i: usize, t: f32| jet.point((i as f32 - 6.) / 6., t);
    let colors = [
        MINT, WATER, 0x3c9396, 0x62c6c1, 0xbceede, 0x58adae, 0x34888c, WATER, 0x5dc5c0, MINT,
        0x50aba8, 0x389b9a, 0x98e9dc,
    ];
    for i in range {
        let tone = |k: usize, j| match j {
            0 | 10 => FOAM,
            1 | 9 if !k.is_multiple_of(3) => MINT,
            _ => colors[k],
        };
        for j in 0..10 {
            let a = j as f32 * 0.1;
            let t = a + 0.1;
            b.face(
                &[edge(i, a), edge(i + 1, a), edge(i + 1, t), edge(i, t)],
                &[
                    tone(i, j),
                    tone(i + 1, j),
                    tone(i + 1, j + 1),
                    tone(i, j + 1),
                ],
                X - Z,
            );
        }
    }
    b
}

pub(crate) fn moving() -> Vec<(Paint, Race)> {
    let mut parts = Vec::with_capacity(29);
    let mut d = Dice(2849);
    let lip = Jet::new(true, 0.);
    parts.push((curtain(lip, 0..12), Race::Curtain(lip)));
    for i in 0..3 {
        let jet = Jet::new(false, i as f32 - 1.);
        parts.push((curtain(jet, i * 4..i * 4 + 4), Race::Curtain(jet)));
    }
    for upper in [true, false] {
        let count = if upper { 3 } else { 6 };
        for i in 0..count {
            let mut b = Paint::default();
            let jet = Jet::new(upper, (i % 3) as f32 - 1.);
            for _ in 0..4 {
                let a = d.between(-0.056, 0.056);
                let q = v(0.44 * a + 0.023, d.between(-0.07, 0.07), 0.91 * a - 0.022);
                let w = v(0.44, 0., 0.91) * d.between(0.009, 0.03);
                let h = d.between(0.044, 0.245);
                b.face(
                    &[q - w, q - Y * h, q + w, q + Y * h * 0.72],
                    &[MINT, FOAM, FOAM, WATER],
                    X - Z,
                );
            }
            parts.push((
                b,
                Race::Runlet {
                    jet,
                    delay: i as f32 / count as f32,
                },
            ));
        }
    }
    for i in 0..6 {
        let mut b = Paint::default();
        for _ in 0..4 {
            let p = v(d.between(-0.135, 0.105), -0.014, d.between(-0.098, 0.098));
            b.oval(
                p,
                v(0.205, 0.16, 0.141) * d.between(0.61, 1.12),
                d.pick(&[MINT, FOAM, 0xb1e8d3]),
                6,
            );
        }
        parts.push((
            b,
            Race::Spume {
                delay: i as f32 / 6.,
                jet: Jet::new(false, (i % 3) as f32 - 1.),
            },
        ));
    }
    for i in 0..4 {
        let delay = i as f32 * 0.25;
        let mut b = Paint::default();
        for _ in 0..7 {
            let q = v(
                d.between(-0.06, 0.16),
                d.between(-0.052, 0.084),
                d.between(-0.158, 0.143),
            );
            b.oval(
                q,
                v(0.024, 0.048, 0.024) * d.between(0.46, 1.38),
                d.pick(&[FOAM, MINT]),
                4,
            );
        }
        parts.push((
            b,
            Race::Spray {
                stream: (i != 0).then(|| Jet::new(false, i as f32 - 2.)),
                delay,
            },
        ));
    }
    let mut wake = Paint::default();
    for i in -5..5 {
        let edge = |n: f32| v(0.19 * n.cos(), 0., 0.51 * n.sin());
        let a = edge(i as f32 * 0.29);
        let c = edge((i as f32 + 0.94) * 0.29);
        let lift = Y * d.between(0.023, 0.077);
        wake.face(
            &[a, a + lift - X * 0.057, c + lift - X * 0.057, c],
            &[WATER, FOAM, MINT, WATER],
            Y,
        );
    }
    parts.push((wake, Race::Wake));
    for i in 0..5 {
        let mut b = Paint::default();
        for _ in 0..10 {
            let z = d.between(-0.5, 0.5);
            let p = v(d.between(-0.19, 0.22) - z * z, d.between(0., 0.006), z);
            let w = v(1., 0., -0.16) * d.between(0.045, 0.21);
            b.face(
                &[p - w, p - Z * 0.018, p + w, p + Z * 0.029],
                &[WATER, d.pick(&[MINT, FOAM, WATER]), WATER, MINT],
                Y,
            );
        }
        parts.push((b, Race::Drift(i as f32 * 0.2)));
    }
    parts
}

impl Race {
    fn pose(&self, seconds: f32, wind: f32) -> Transform {
        match *self {
            Self::Curtain(jet) => jet.sheet(seconds, wind),
            Self::Runlet { jet, delay } => {
                let t = (seconds / jet.flight + delay).fract();
                let tr = jet.sheet(seconds, wind);
                let velocity = jet.velocity - Y * (G * t * jet.flight);
                let taper = (t.min(1. - t) * 9.).clamp(0.001, 1.);
                Transform::from_translation(tr.transform_point(jet.center(t)))
                    .with_rotation(Quat::from_rotation_arc(-Y, velocity.normalize()))
                    .with_scale(v(1., 0.34 + velocity.length() * 0.154, 1.) * taper)
            }
            Self::Spume { jet, delay } => {
                let t = (seconds * 1.63 + delay).fract();
                let hit = jet.sheet(seconds, wind).transform_point(jet.center(1.));
                Transform::from_translation(hit + X * (0.195 * t))
                    .with_scale(v(1. + t, 1.47 - t, 1.22) * (PI * t).sin().max(0.001))
            }
            Self::Spray { stream, delay } => {
                // The heavy paddle throws a distinct fan once per bucket.
                // The waterfall continuously ejects lighter spray.
                let (interval, velocity) = if stream.is_none() {
                    (PERIOD, v(0.85, 2.26, -1.24))
                } else {
                    (PERIOD * 0.5, v(0.99, 1.5 + delay, (delay - 0.45) * 1.74))
                };
                let age = (seconds + interval * delay).rem_euclid(interval);
                let flight = 2. * velocity.y / G;
                let t = (age / flight).min(1.);
                let dt = flight * t;
                let origin = if let Some(jet) = stream {
                    let launch = seconds - dt;
                    jet.sheet(launch, wire::gust(wire::WHEEL, launch))
                        .transform_point(jet.center(1.))
                } else {
                    bucket(13.)
                }
                .with_y(POOL.y);
                let speed = velocity + v(0.85 * wind, -G, 0.) * (0.5 * dt);
                Transform::from_translation(origin + dt * speed)
                    .with_scale(v(1. + t, 1.12, 0.61 + t) * (PI * t).sin().max(0.001))
            }
            Self::Wake => {
                let t = (seconds / PERIOD).fract();
                let crest = bucket(13.).with_y(POOL.y + 0.004) + v(0.70 * t, 0., -0.24 * t);
                Transform::from_translation(crest)
                    .with_scale(v(1., 1.6 - t, 0.48 + 0.89 * t) * (PI * t).sin().max(0.001).sqrt())
            }
            Self::Drift(delay) => {
                // Foam stretches away from the wheel, converging on the
                // scupper in hamlet::outlet. Keep both ends inside the stone.
                let t = (seconds / (4. * PERIOD) + delay).fract();
                let drift = v(2.91 * t, 0.006, -0.28 * t * t + 0.065 * wind);
                let spread = (PI * t).sin().max(0.001);
                Transform::from_translation(IMPACT + drift)
                    .with_scale(v(0.76 + t, 1., 0.82) * spread.sqrt())
            }
        }
    }
}

pub(crate) fn animate(game: Res<crate::Game>, mut parts: Query<(&Race, &mut Transform)>) {
    let seconds = game.view.tick as f32 / wire::HZ as f32;
    let wind = wire::gust(wire::WHEEL, seconds);
    for (kind, mut tr) in &mut parts {
        *tr = kind.pose(seconds, wind);
        // Paint uses district +Z. Mirror both position and rotation into Bevy.
        tr.translation = (tr.translation + PLACEMENT) * v(1., 1., -1.);
        let q = tr.rotation;
        tr.rotation = Quat::from_xyzw(-q.x, -q.y, q.z, q.w);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn catch_and_impact_match_the_wheel_and_sound() {
        let upper = Jet::new(true, 0.);
        let lower = Jet::new(false, 0.);
        for i in -6..=6 {
            let at = i as f32 / 6.;
            let join = upper.origin + upper.point(at, 1.);
            let lip = lower.origin + lower.point(at, 0.);
            assert!(join.distance(lip) < 0.001);
            assert!((lower.origin.y + lower.point(at, 1.).y - POOL.y).abs() < 0.001);
        }
        assert!((bucket(13.).y - POOL.y).abs() < 0.001);
        let paddle = Race::Spray {
            stream: None,
            delay: 0.,
        };
        for tooth in 0..18 {
            let start = tooth as f32 * PERIOD;
            let height = |age| paddle.pose(start + age, 0.).translation.y - POOL.y;
            assert!(height(0.).abs() < 0.001);
            assert!(height(0.2) > 0.24);
            assert!(height(0.46).abs() < 0.002);
        }
    }

    #[test]
    fn one_revolution_keeps_moving_anchors_over_the_trough() {
        for (_, kind) in moving() {
            for tick in 0..=(TAU * wire::HZ as f32 / SPEED).ceil() as u32 {
                let time = tick as f32 / wire::HZ as f32;
                let pose = kind.pose(time, wire::gust(wire::WHEEL, time));
                assert!(pose.scale.min_element() > 0. && pose.rotation.is_normalized());
                let d = (pose.translation - POOL).abs();
                assert!(d.x < 1.83 && d.z < 1. && pose.translation.y >= POOL.y - 0.03);
            }
        }
    }

    #[test]
    fn gust_moves_jet_and_foam_together_without_detaching_the_lip() {
        let jet = Jet::new(false, 0.);
        let spill = Race::Curtain(jet);
        let foam = Race::Spume { jet, delay: 0. };
        let point = |wind| spill.pose(0., wind).transform_point(jet.center(1.));
        assert!(point(1.).x > point(-1.).x + 0.1);
        for wind in [-1., 0., 1.] {
            assert_eq!(spill.pose(0., wind).translation, bucket(7.));
            assert_eq!(foam.pose(0., wind).translation, point(wind));
        }
    }
}
