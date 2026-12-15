//! A single taut cable with opposite moving ends. Distances here are in
//! metres along the cable, so the lashings run over both sheaves without
//! sliding on them. The armature is driven by the resolved gate travel.
use super::*;
use std::f32::consts::{FRAC_PI_2, TAU};

const R: f32 = 0.39;
// Dimensions above the closed gate sill. RISE is the authority's full
// clearance for View.gate == 1. The beam and carriage share this travel.
const RISE: f32 = 3.5;
const AXLE: f32 = 7.84;
const EYE: f32 = 3.53 + 0.15;
const WEIGHT: f32 = 5.65;
const CATCH: f32 = 0.34;
const BAR: f32 = 0.093;
const PAWL: f32 = 0.104;
const LINE: u32 = 0xc68a47;
const IRON: u32 = 0x24313b;

#[derive(Component, Clone, Copy)]
pub(super) enum Part {
    Lift,
    Ballast,
    Cable(bool),
    Wheel(bool),
    Binding(f32),
    Gauge,
    Pawl,
}

struct Rig {
    along: Vec3,
    start: Vec3,
    end: Vec3,
    gauge: Vec3,
    side: f32,
}

fn world(q: Vec3) -> Vec3 {
    v(q.x, q.y, -q.z)
}

impl Rig {
    fn new(m: &Layout) -> Self {
        let axle = height(m.seed, GATE) + AXLE;
        let start = v(0., axle, GATE);
        let end = v(m.side * 3.13, axle, GATE - 0.98);
        let gauge = v(
            m.plate.x + m.side * (m.half_plate + 0.16),
            height(m.seed, m.plate.z) + 1.43,
            m.plate.z + 0.60,
        );
        Self {
            along: (end - start).normalize(),
            start,
            end,
            gauge,
            side: m.side,
        }
    }
    fn hub(&self, right: bool) -> Vec3 {
        if right {
            self.end - self.along * R
        } else {
            self.start + self.along * R
        }
    }
    fn drop(&self, right: bool, lift: f32) -> f32 {
        if right {
            AXLE - WEIGHT + lift
        } else {
            AXLE - EYE - lift
        }
    }
    fn run(&self) -> f32 {
        self.hub(false).distance(self.hub(true))
    }
    // Point and tangent. Zero is the rising leg's first tangent point.
    fn path(&self, s: f32) -> (Vec3, Vec3) {
        let arc = FRAC_PI_2 * R;
        let span = self.run();
        if s < 0. {
            return (self.start + Y * s, Y);
        }
        if s > span + 2. * arc {
            return (self.end - Y * (s - span - 2. * arc), -Y);
        }
        if (arc..=arc + span).contains(&s) {
            return (self.hub(false) + Y * R + self.along * (s - arc), self.along);
        }
        let right = s > arc + span;
        let t = if right { (s - span) / R } else { s / R };
        let (sin, cos) = t.sin_cos();
        (
            self.hub(right) + (Y * sin - self.along * cos) * R,
            Y * cos + self.along * sin,
        )
    }
    fn pose(&self, part: Part, view: &wire::View) -> Transform {
        let lift = view.gate * RISE;
        let at = |p| Transform::from_translation(world(p));
        match part {
            Part::Lift => at(self.start - Y * self.drop(false, lift)),
            Part::Ballast => at(self.end - Y * self.drop(true, lift)),
            Part::Cable(right) => {
                let len = self.drop(right, lift);
                at(if right { self.end } else { self.start }).with_scale(v(1., len, 1.))
            }
            Part::Wheel(right) => at(self.hub(right)).with_rotation(
                Quat::from_rotation_y(self.along.z.atan2(self.along.x))
                    * Quat::from_rotation_z(-lift / R),
            ),
            Part::Binding(s) => {
                let (q, dir) = self.path(s + lift);
                at(q).with_rotation(Quat::from_rotation_arc(Y, world(dir)))
            }
            Part::Gauge => at(self.gauge - Z * 0.106).with_rotation(Quat::from_rotation_z(
                1.88 - (view.load * 0.052).clamp(0., 3.76),
            )),
            Part::Pawl => {
                // At full travel the pawl bears on the carriage's return bar.
                let rest = -self.drop(true, RISE) - CATCH + 0.5 * (BAR + PAWL);
                at(self.end + v(self.side * 0.49, rest, -0.22)).with_rotation(
                    Quat::from_rotation_z(if view.latched { 0. } else { self.side * 1.22 }),
                )
            }
        }
    }
}

pub(super) fn animate(g: Res<Game>, mut pieces: Query<(&Part, &mut Transform)>) {
    let rig = Rig::new(&g.map);
    for (part, mut t) in &mut pieces {
        *t = rig.pose(*part, &g.view);
    }
}

fn wheel() -> Paint {
    let mut b = Paint::default();
    b.spar(-Z * 0.24, Z * 0.24, 0.122, 0.122, COPPER, 16);
    for s in [-1., 1.] {
        let q = Z * s * 0.087;
        b.band(q, X, Y, 0.29, 0.435, 0., TAU, BLUE);
        b.band(q * 1.06, X, Y, 0.365, 0.393, 0., TAU, GOLD);
        b.spar(Z * s * 0.235, Z * s * 0.264, 0.109, 0.083, GOLD, 8);
    }
    for i in 0..8 {
        let a = i as f32 * TAU / 8.;
        let spoke = X * a.cos() + Y * a.sin();
        b.beam(
            spoke * 0.09,
            spoke * 0.35,
            0.071,
            if i == 0 { GOLD } else { WOOD },
        );
    }
    b
}

pub(super) fn spawn(
    commands: &mut Commands,
    meshes: &mut Assets<Mesh>,
    surface: &Handle<Surface>,
    m: &Layout,
) {
    let rig = Rig::new(m);
    let axis = rig.along.cross(Y);
    let outer = X * m.side;
    let mut frame = Paint::default();
    let mut add = |part, mesh: Handle<Mesh>| {
        commands.spawn((
            District,
            Mesh3d(mesh),
            MeshMaterial3d(surface.clone()),
            part,
            rig.pose(part, &wire::View::default()),
        ));
    };
    let wheel = meshes.add(wheel().mesh());
    let mut cable = Paint::default();
    cable.spar(Vec3::ZERO, -Y, 0.04, 0.04, LINE, 8);
    let cable = meshes.add(cable.mesh());
    let arc = FRAC_PI_2 * R;
    for right in [false, true] {
        add(Part::Wheel(right), wheel.clone());
        add(Part::Cable(right), cable.clone());
        let hub = rig.hub(right);
        let start = if right { arc + rig.run() } else { 0. };
        for i in 0..10 {
            let s = start + i as f32 * arc / 10.;
            frame.spar(
                rig.path(s).0,
                rig.path(s + arc / 10.).0,
                0.04,
                0.04,
                LINE,
                7,
            );
        }
        for side in [-1., 1.] {
            let q = hub + axis * side * 0.164;
            frame.beam(q, q + Y * 0.76, 0.112, WOOD);
            frame.spar(q - axis * 0.043, q + axis * 0.043, 0.146, 0.146, BLUE, 12);
        }
    }
    frame.spar(
        rig.path(arc).0,
        rig.path(arc + rig.run()).0,
        0.04,
        0.04,
        LINE,
        8,
    );
    let crown = rig.start + Y * 0.72;
    // Centre the header on the sheaves, including the near-side bearing
    // over the opening. Both brackets meet the timber along its full run.
    frame.beam(
        crown - rig.along * 2.51,
        crown + rig.along * 4.12,
        0.31,
        WOOD,
    );
    for s in [-1., 1.] {
        let q = rig.end + X * s * 0.49;
        let foot = q.with_y(height(m.seed, GATE));
        frame.block(foot + Y * 0.19, v(0.32, 0.38, 0.39), BLUE);
        frame.beam(foot, q + Y * 0.8, 0.143, WOOD);
        frame.beam(foot + Y * 0.24 - Z * 0.077, q - Z * 0.077, 0.055, COPPER);
        for h in [0.47, 3.4, 6.41] {
            let lug = foot + Y * h;
            frame.beam(lug, lug + Z * 0.75, 0.154, IRON);
            frame.block(lug, v(0.19, 0.136, 0.2), GOLD);
        }
        let post = crown + outer * s * 2.12 - Z * (s * 0.66);
        frame.beam(post - Y * 3.2, post, 0.214, WOOD);
        for below in [3.1, 1.85] {
            let join = post - Y * below;
            frame.beam(join, join.with_z(GATE), 0.18, COPPER);
        }
        frame.beam(
            post - Y * 1.18,
            post - outer * s * 0.94 + Z * s * 0.294,
            0.136,
            IRON,
        );
    }
    let mut lift = Paint::default();
    lift.block(-Y * 0.26, v(0.44, 0.29, 0.39), BLUE);
    lift.spar(-Y * 0.2, Y * 0.037, 0.12, 0.072, COPPER, 8);
    lift.spar(-Y * 0.055, Y * 0.016, 0.127, 0.127, GOLD, 8);
    add(Part::Lift, meshes.add(lift.mesh()));
    let mut weight = Paint::default();
    weight.profile(
        Vec3::ZERO,
        &[
            (-1.03, 0.184, BLUE),
            (-0.93, 0.32, COPPER),
            (-0.86, 0.33, IRON),
            (-0.31, 0.33, GOLD),
            (-0.26, 0.33, BLUE),
            (-0.11, 0.133, COPPER),
            (0.02, 0.071, IRON),
        ],
        12,
    );
    weight.spar(-Y * 1.047, -Y * 1.022, 0.184, 0.19, IRON, 12);
    for y in [-0.86, -CATCH] {
        weight.block(Y * y, v(1.07, BAR, 0.24), BLUE);
        for s in [-1., 1.] {
            weight.block(v(0.49 * s, y, -0.137), v(0.17, 0.13, 0.061), COPPER);
        }
    }
    for side in [-1., 1.] {
        weight.beam(
            v(side * 0.164, -0.54, -0.338),
            v(0., -0.72, -0.338),
            0.06,
            GOLD,
        );
    }
    add(Part::Ballast, meshes.add(weight.mesh()));
    // Splices have fixed lengths and spacing, even where straight runs
    // shorten to make room for the opening gate.
    let mut binding = Paint::default();
    binding.spar(-Y * 0.041, Y * 0.041, 0.054, 0.054, CREAM, 7);
    let binding = meshes.add(binding.mesh());
    let mut s = 0.23 - rig.drop(false, 0.);
    while s < 2. * arc + rig.run() + rig.drop(true, 0.) - 0.1 {
        add(Part::Binding(s), binding.clone());
        s += 0.53;
    }
    let mut pawl = Paint::default();
    pawl.beam(Vec3::ZERO, -outer * 0.385, PAWL, GOLD);
    pawl.spar(-Z * 0.07, Z * 0.26, 0.093, 0.093, COPPER, 8);
    add(Part::Pawl, meshes.add(pawl.mesh()));
    // The scale itself has zero travel. A copper pressure line runs up
    // its timber mast and across the yard into the winch bearing.
    let gauge = rig.gauge;
    let inlet = gauge - Y * 1.35;
    let head = gauge + Y * 3.34;
    let turn = head - outer * 0.79;
    let motor = rig.hub(true) + axis * 0.164 * m.side;
    let feed = rig.end + outer * 0.49 + Z * 0.22;
    let line = [
        inlet - outer * 0.33,
        inlet,
        head,
        turn,
        feed.with_y(head.y),
        feed - Y * 0.68,
        motor,
    ];
    for w in line.windows(2) {
        frame.spar(w[0], w[1], 0.053, 0.053, COPPER, 9);
        frame.oval(w[1], Vec3::splat(0.092), GOLD, 6);
    }
    frame.spar(gauge + Z * 0.184, gauge - Z * 0.058, 0.265, 0.265, BLUE, 20);
    frame.band(gauge - Z * 0.06, X, Y, 0.214, 0.264, 0., TAU, GOLD);
    for i in -3..=3 {
        let a = i as f32 * 0.59;
        let dir = Y * a.cos() + X * a.sin();
        frame.beam(
            gauge + dir * 0.148 - Z * 0.068,
            gauge + dir * 0.211 - Z * 0.068,
            0.022,
            if i == 0 { GOLD } else { CREAM },
        );
    }
    let mut needle = Paint::default();
    needle.beam(-Y * 0.04, Y * 0.184, 0.029, ROSE);
    needle.spar(-Z * 0.018, Z * 0.048, 0.044, 0.044, GOLD, 8);
    add(Part::Gauge, meshes.add(needle.mesh()));
    commands.spawn((
        District,
        Mesh3d(meshes.add(frame.mesh())),
        MeshMaterial3d(surface.clone()),
    ));
}

#[test]
fn taut_at_both_stops_and_during_an_obstruction() {
    for side in [-1., 1.] {
        let rig = Rig::new(&Layout {
            seed: wire::worlds::id(0),
            side,
            ..Default::default()
        });
        let curve = 2. * R * FRAC_PI_2 + rig.run();
        let total = curve + rig.drop(false, 0.) + rig.drop(true, 0.);
        for gate in [0., 0.42, 0.42, 0.18, 1.] {
            let view = wire::View {
                gate,
                ..Default::default()
            };
            let lift = gate * RISE;
            let line_start = rig.drop(false, lift);
            assert!((line_start + rig.drop(true, lift) + curve - total).abs() < 1e-5);
            for (part, right) in [(Part::Lift, false), (Part::Ballast, true)] {
                let q = rig.pose(part, &view).translation;
                let cable = rig.pose(Part::Cable(right), &view);
                assert!(cable.scale.y > 0.4);
                assert!(cable.transform_point(-Y).distance(q) < 1e-5);
                let s = if right {
                    total - line_start
                } else {
                    -line_start
                };
                assert!(world(rig.path(s).0).distance(q) < 1e-5);
            }
        }
    }
}

#[test]
fn the_lifting_eye_follows_the_gate_and_the_pawl_meets_the_return_bar() {
    let seed = wire::worlds::id(wire::worlds::COUNT - 1);
    for side in [-1., 1.] {
        let plate = p(2. * side, GATE - 5.);
        let rig = Rig::new(&Layout {
            seed,
            side,
            plate,
            ..Default::default()
        });
        let mut view = wire::View::default();
        for gate in [0., 0.51, 1.] {
            view.gate = gate;
            let eye = rig.pose(Part::Lift, &view).translation;
            assert!(eye.distance(at(p(0., GATE), height(seed, GATE) + EYE + gate * RISE)) < 1e-5);
            let dial = rig.pose(Part::Gauge, &view).translation;
            assert!((dial.y - height(seed, plate.z) - 1.43).abs() < 1e-5);
            let underside = rig.pose(Part::Ballast, &view).translation.y - 1.047;
            assert!(underside > height(seed, GATE) + 1.);
        }
        view.latched = true;
        let pawl = rig.pose(Part::Pawl, &view);
        let bar = rig.pose(Part::Ballast, &view).translation.y - CATCH + 0.5 * BAR;
        assert!((pawl.translation.y - 0.5 * PAWL - bar).abs() < 1e-5);
        assert_eq!(pawl.rotation, Quat::IDENTITY);
    }
}
