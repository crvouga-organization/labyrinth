//! Cinnamon martins. The server supplies every path and call. One pose per
//! bird keeps the wrist, primary feathers and wing attached between packets.
use super::*;
use std::f32::consts::TAU;

const INK: u32 = 0x172139;
const OIL: u32 = 0x285272;
const MILK: u32 = 0xffedc6;
const RUST: u32 = 0xd86536;
const WRIST: f32 = 0.089;
const HIP: f32 = 0.034;
const SHANK: f32 = 0.032;

#[derive(Clone, Copy)]
enum Part {
    Body,
    Head,
    Bill,
    Feet,
    Arm(f32),
    Hand(f32),
    Fork(f32),
}
const PARTS: [Part; 10] = [
    Part::Body,
    Part::Head,
    Part::Bill,
    Part::Feet,
    Part::Arm(-1.),
    Part::Arm(1.),
    Part::Hand(-1.),
    Part::Hand(1.),
    Part::Fork(-1.),
    Part::Fork(1.),
];

#[derive(Component)]
pub(super) struct Plumage(usize, Part);

pub(super) fn spawn(commands: &mut Commands, meshes: &mut Assets<Mesh>, surface: &Handle<Surface>) {
    for part in PARTS {
        let mesh = meshes.add(paint_part(part).mesh());
        for i in 0..BIRDS {
            commands.spawn((
                District,
                Plumage(i, part),
                Mesh3d(mesh.clone()),
                MeshMaterial3d(surface.clone()),
                Visibility::Hidden,
            ));
        }
    }
}

// The cross sections run from rump to bill. The warm underparts taper
// into the bib, with a dark collar below the cinnamon throat.
fn shell(b: &mut Paint, rows: &[(f32, f32, f32, f32, u32, u32)]) {
    let point = |i: usize, j: usize| {
        let (z, y, w, h, ..) = rows[i];
        let (s, c) = (j as f32 * TAU / 8.).sin_cos();
        v(w * s, y + h * c, z)
    };
    for i in 0..rows.len() - 1 {
        for j in 0..8 {
            let a = point(i, j);
            let e = point(i + 1, j + 1);
            let col = if (2..6).contains(&j) {
                rows[i].5
            } else {
                rows[i].4
            };
            b.face(
                &[a, point(i, j + 1), e, point(i + 1, j)],
                &[col, tint(col, 0.93), col, tint(col, 1.08)],
                (a + e) * v(1., 1., 0.),
            );
        }
    }
    for (k, out) in [(0, -Z), (rows.len() - 1, Z)] {
        let ring: [_; 8] = std::array::from_fn(|j| point(k, j));
        b.face(&ring, &[rows[k].4], out);
    }
}

// A folded vane with a central ridge and a lighter leading edge.
fn feather(b: &mut Paint, a: Vec3, tip: Vec3, w: Vec3, col: u32) {
    let m = a.lerp(tip, 0.37);
    let rib = m + Y * 0.005;
    for s in [-1., 1.] {
        b.face(&[a, m + w * s, rib], &[INK, col, col], Y);
        b.face(&[rib, m + w * s, tip], &[col, tint(col, 0.8), INK], Y);
    }
}

fn paint_part(part: Part) -> Paint {
    let mut b = Paint::default();
    match part {
        Part::Body => shell(
            &mut b,
            &[
                (-0.098, 0.009, 0.012, 0.01, INK, MILK),
                (-0.056, 0.003, 0.028, 0.025, OIL, MILK),
                (0.008, 0., 0.043, 0.04, INK, MILK),
                (0.043, 0.003, 0.038, 0.036, OIL, INK),
                (0.065, 0.009, 0.023, 0.026, INK, RUST),
            ],
        ),
        Part::Head => {
            shell(
                &mut b,
                &[
                    (-0.035, 0., 0.017, 0.021, INK, RUST),
                    (-0.009, 0.003, 0.035, 0.034, OIL, RUST),
                    (0.014, 0.002, 0.033, 0.031, INK, RUST),
                    (0.033, -0.001, 0.016, 0.017, RUST, 0xfb9846),
                ],
            );
            for side in [-1., 1.] {
                let q = v(0.033 * side, 0.005, 0.01);
                let wing = q - X * side * 0.006;
                b.face(
                    &[wing - Z * 0.038, q + Y * 0.013, q + Z * 0.012],
                    &[OIL, MILK, MILK],
                    X * side,
                );
                b.oval(q, v(0.004, 0.008, 0.008), 0x120e1c, 4);
                let p = q + X * side * 0.004 + Y * 0.003 + Z * 0.002;
                b.face(
                    &[p - Z * 0.003, p + Y * 0.003, p + Z * 0.002],
                    &[MILK],
                    X * side,
                );
            }
            feather(
                &mut b,
                v(0., -0.002, 0.021),
                v(0., -0.006, 0.059),
                X * 0.014,
                INK,
            );
        }
        Part::Bill => feather(&mut b, Vec3::ZERO, Z * 0.03, X * 0.013, 0xf6b048),
        Part::Feet => {
            for s in [-1., 1.] {
                let q = X * s * 0.015;
                let heel = q - Y * SHANK - Z * 0.007;
                b.spar(q, heel, 0.003, 0.002, 0x904b35, 3);
                for x in [-1., 1.] {
                    b.face(
                        &[
                            heel - X * 0.003,
                            heel + X * 0.003,
                            heel + Z * 0.02 + X * x * 0.008,
                        ],
                        &[0xdd8840],
                        Y,
                    );
                }
            }
        }
        Part::Fork(s) => {
            feather(
                &mut b,
                X * s * 0.008,
                v(s * 0.03, 0., -0.117),
                X * 0.02,
                OIL,
            );
            feather(
                &mut b,
                Vec3::ZERO,
                v(s * 0.015, 0.003, -0.073),
                X * 0.019,
                INK,
            );
            b.face(
                &[
                    v(0.023 * s, 0.004, -0.086),
                    v(0.012 * s, 0.005, -0.063),
                    v(0.029 * s, 0.005, -0.065),
                ],
                &[MILK],
                Y,
            );
        }
        Part::Arm(s) => {
            let wrist = X * s * WRIST;
            b.face(
                &[-Z * 0.065, Z * 0.01, wrist + Z * 0.012, wrist - Z * 0.04],
                &[INK, OIL, OIL, INK],
                Y,
            );
            for i in 0..5 {
                let d = i as f32 * 0.016;
                let q = X * s * d + Y * 0.001;
                feather(
                    &mut b,
                    q,
                    q + v(s * 0.025, 0., d * 0.38 - 0.075),
                    X * 0.019,
                    OIL,
                );
            }
            b.face(
                &[
                    v(s * 0.005, 0.008, -0.015),
                    v(s * 0.045, 0.008, -0.039),
                    v(s * 0.087, 0.007, -0.019),
                ],
                &[MILK, MILK, 0x92bec4],
                Y,
            );
        }
        Part::Hand(s) => {
            let point = v(0.149 * s, -0.013, -0.066);
            b.face(&[Z * 0.012, -Z * 0.04, point], &[OIL, INK, INK], Y);
            for j in 0..6 {
                let u = j as f32 / 5.;
                let q = Z * (0.011 - u * 0.056);
                let tip = point - v(0.115 * s * u * u, 0., 0.021 * (u * 3.).sin());
                feather(&mut b, q, tip, Z * 0.013, if j < 2 { OIL } else { INK });
            }
        }
    }
    b
}

#[derive(Default)]
pub(super) struct Flight {
    district: Option<(u64, u32)>,
    last: Vec3,
    since: f32,
    pos: Vec3,
    yaw: f32,
    bank: f32,
    tilt: f32,
    flight: f32,
    hop: f32,
    effort: f32,
    phase: f32,
    chirp: f32,
    look: f32,
    rest: f32,
    breeze: f32,
}

impl Flight {
    fn update(&mut self, i: usize, bird: &Bird, dt: f32, seed: u64, view: &wire::View) {
        let pos = at(bird.pos, bird.y);
        let district = Some((seed, view.run));
        let reset = self.district != district || self.pos.distance_squared(pos) > 4.;
        if reset {
            self.phase = (i as f32 * 0.618).fract() * TAU;
            self.district = district;
            self.yaw = bird.yaw;
        }
        let follow = |rate: f32| if reset { 1. } else { 1. - (-rate * dt).exp() };
        if pos != self.last || reset {
            self.since = 0.;
            self.last = pos;
        } else {
            self.since = (self.since + dt).min(1. / HZ as f32);
        }
        // Coast only as far as the next packet, never invent a flight path.
        let direction = forward(bird.yaw);
        let velocity = at(direction * bird.speed, bird.climb);
        let ahead = if bird.airborne {
            velocity * self.since
        } else {
            Vec3::ZERO
        };
        self.pos = self.pos.lerp(pos + ahead, follow(29.));
        // Packets quantize the feet to centimetres. Recover a stationary
        // bird's support at the interpolated point, including the footbridge.
        // A moving bird already carries the authority's hop or flight height.
        let grounded = !bird.airborne && bird.speed == 0. && bird.climb == 0.;
        if grounded {
            self.pos.y = wire::port::floor(seed, p(self.pos.x, -self.pos.z));
        }
        let error = bird.yaw - self.yaw;
        let turn = error.sin().atan2(error.cos());
        self.yaw += turn * follow(14.);
        let air = f32::from(bird.airborne);
        self.flight += (air - self.flight) * follow(16.);
        let hop = (1. - air) * bird.speed.min(1.);
        self.hop += (hop - self.hop) * follow(27.);
        let bank = (-turn * bird.speed * 0.74).clamp(-0.98, 0.98) * air;
        self.bank += (bank - self.bank) * follow(9.);
        let pitch = bird.climb.atan2(bird.speed.max(1.2)).clamp(-0.7, 0.74);
        self.tilt += (pitch * (air + 0.35 * hop) - self.tilt) * follow(12.);
        // Brake with open primaries on descent. Settle into a shallow
        // dihedral when a straight, fast glide supplies its own lift.
        let drive =
            (1.17 - bird.speed * 0.33 + bird.climb * 0.31 + self.bank.abs() * 0.52).clamp(0., 1.);
        self.effort += (drive - self.effort) * follow(11.);
        self.phase = (self.phase + dt * TAU * (3.9 + self.effort * 2.55 + 0.12 * i as f32)) % TAU;
        self.chirp +=
            (f32::from(bird.sing) - self.chirp) * follow(if bird.sing { 42. } else { 10. });
        self.look += (turn.clamp(-0.69, 0.69) - self.look) * follow(19.);
        // A quiet bird can tuck into its breast as the light fades. A
        // call, turn or takeoff opens the posture immediately, even at night.
        let quiet = grounded && !bird.sing && turn.abs() < 0.1;
        let dusk = view.clock.saturating_sub(DUSK) as f32 / (NIGHT - DUSK) as f32;
        let dawn = DAY.saturating_sub(view.clock) as f32 / (40 * HZ) as f32;
        let rest = if quiet { dusk.min(dawn).min(1.) } else { 0. };
        self.rest += (rest - self.rest) * follow(if quiet { 2. } else { 25. });
        let breeze = gust(bird.pos, view.tick as f32 / HZ as f32);
        self.breeze += (breeze - self.breeze) * follow(12.);
    }

    fn pose(&self, part: Part) -> Transform {
        let flight = self.flight;
        let perch = 1. - flight;
        let beat = self.phase.sin();
        let work = self.effort * flight;
        let pitch = 0.33 * perch + self.tilt - work * beat * 0.047;
        // The feet sit below the pitched hip. Find the root from that
        // contact before folding the legs and transferring lift to the wings.
        let support = SHANK + HIP * pitch.cos();
        let bob = support + flight * (0.091 - support) - work * beat * 0.009;
        let body = Transform::from_translation(self.pos + Y * bob).with_rotation(
            Quat::from_rotation_y(-self.yaw)
                * Quat::from_rotation_x(pitch)
                * Quat::from_rotation_z(self.bank),
        );
        let wing = |s: f32| {
            let sweep = -1.47 * perch - 0.095 - self.bank * s * 0.14 + 0.12 * self.hop;
            let rise = flight * (0.145 + self.effort * beat * 0.96) + 0.092 * perch;
            Transform::from_xyz(s * (0.027 + 0.008 * perch), 0.016, -0.026)
                .with_rotation(
                    Quat::from_rotation_y(s * sweep)
                        * Quat::from_rotation_z(s * rise)
                        * Quat::from_rotation_x(1.46 * perch),
                )
                .with_scale(v(1. - 0.30 * perch, 1., 1. - 0.51 * perch))
        };
        let joint = match part {
            Part::Body => return body,
            Part::Arm(s) => wing(s),
            Part::Hand(s) => {
                let arm = wing(s);
                let lag = (self.phase - 0.95).sin() * 0.52 * work;
                let fold = -0.24 * perch + 0.3 * work * (-beat).max(0.);
                Transform::from_translation(arm.transform_point(X * s * WRIST))
                    .with_rotation(
                        arm.rotation
                            * Quat::from_rotation_y(-s * fold)
                            * Quat::from_rotation_z(s * (lag - 0.08 - 0.085 * perch)),
                    )
                    .with_scale(arm.scale)
            }
            Part::Fork(s) => {
                let fan = flight * (0.14 + 0.35 * self.effort + 0.27 * self.bank.abs());
                Transform::from_xyz(s * 0.004, 0.01, 0.08).with_rotation(
                    Quat::from_rotation_y(s * fan + 0.075 * self.breeze * perch)
                        * Quat::from_rotation_x(
                            -0.09 * perch
                                + self.tilt * 0.42
                                + 0.1 * beat * work
                                + 0.11 * self.chirp,
                        ),
                )
            }
            Part::Feet => Transform::from_xyz(0., -HIP, 0.).with_rotation(Quat::from_rotation_x(
                -pitch * perch - 1.41 * flight - 0.7 * self.hop,
            )),
            Part::Head | Part::Bill => {
                let head = Transform::from_xyz(
                    0.,
                    0.022 + self.chirp * 0.008 - 0.009 * self.rest,
                    -0.059 + 0.008 * self.rest,
                )
                .with_rotation(
                    Quat::from_rotation_y(-self.look)
                        * Quat::from_rotation_x(
                            -0.3 * perch + 0.38 * self.chirp - 0.42 * self.tilt - 0.36 * self.rest,
                        )
                        * Quat::from_rotation_z(-0.66 * self.bank),
                );
                if matches!(part, Part::Head) {
                    head
                } else {
                    head * Transform::from_xyz(0., -0.009, -0.025)
                        .with_rotation(Quat::from_rotation_x(-self.chirp * (0.49 + 0.22 * beat)))
                }
            }
        };
        body * joint
    }
}

pub(super) fn animate(
    g: Res<Game>,
    time: Res<Time>,
    mut flock: Local<[Flight; BIRDS]>,
    mut parts: Query<(&Plumage, &mut Transform, &mut Visibility)>,
) {
    for (i, bird) in g.birds.iter().enumerate() {
        flock[i].update(i, bird, time.delta_secs(), g.map.seed, &g.view);
    }
    for (part, mut tr, mut vis) in &mut parts {
        *tr = flock[part.0].pose(part.1);
        *vis = Visibility::Inherited;
    }
}

#[test]
fn flock_shares_the_budget_and_keeps_the_wrists_connected() {
    let triangles: usize = PARTS
        .into_iter()
        .map(|p| paint_part(p).indices.len() / 3)
        .sum();
    assert!(triangles < 400, "{triangles} triangles per bird");
    let mut flight = Flight::default();
    let seed = wire::worlds::id(0);
    let view = wire::View::default();
    for i in 0..180 {
        let bird = Bird {
            pos: p(0., 0.),
            y: 1.,
            yaw: 0.031 * i as f32,
            speed: 4.,
            climb: 1.,
            airborne: i < 120,
            sing: i >= 120,
        };
        flight.update(0, &bird, 1. / 60., seed, &view);
        for side in [-1., 1.] {
            let wrist = flight
                .pose(Part::Arm(side))
                .transform_point(X * side * WRIST);
            let hand = flight.pose(Part::Hand(side));
            assert!(wrist.distance(hand.translation) < 1e-5);
        }
    }
    assert!(flight.flight < 0.001);
}

#[test]
fn the_same_bird_can_land_on_a_bridge_rest_and_launch_in_the_dark() {
    let mut flight = Flight::default();
    for &seed in wire::worlds::installed() {
        let mut view = wire::View::default();
        let q = wire::terrain::town::bridge(seed).center;
        let floor = wire::port::floor(seed, q);
        let mut bird = Bird {
            pos: q,
            y: (floor * 100.).round() * 0.01,
            ..Default::default()
        };
        let dt = 1. / 60.;
        flight.update(0, &bird, dt, seed, &view);
        let heel = |flight: &Flight| {
            flight
                .pose(Part::Feet)
                .transform_point(v(0.015, -SHANK, 0.007))
                .y
        };
        assert!(
            (heel(&flight) - floor).abs() < 0.001,
            "bridge on world {seed}"
        );
        let upright = flight.pose(Part::Bill).translation.y;
        view.clock = NIGHT;
        for _ in 0..60 {
            flight.update(0, &bird, dt, seed, &view);
        }
        assert!(flight.pose(Part::Bill).translation.y < upright - 0.01);
        assert!((heel(&flight) - floor).abs() < 0.001);
        bird.airborne = true;
        bird.climb = 2.;
        bird.speed = 3.;
        for _ in 0..12 {
            bird.y += bird.climb * dt;
            bird.pos.z += bird.speed * dt;
            flight.update(0, &bird, dt, seed, &view);
        }
        assert!(flight.rest < 0.01 && heel(&flight) > floor + 0.2);
    }
}
