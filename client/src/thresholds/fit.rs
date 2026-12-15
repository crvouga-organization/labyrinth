//! Split the moving joinery from the near shell before uploading it.
//! Measure in the house kit's local frame so mirroring and stretching a
//! bay cannot accidentally move a piece of wall onto the hinge.
use super::*;
use lab_paint::house as kit;

pub(crate) struct Entry {
    pub(super) id: usize,
    pub(super) home: Dwelling,
    pub(super) fit: kit::Fit,
    pub(super) hinge: Vec3,
    pub(super) leaf: Paint,
    pub(super) lights: Paint,
    pub(super) panes: Paint,
}

impl Entry {
    pub(crate) fn new(id: usize, home: Dwelling, fit: &kit::Fit) -> Self {
        let hinge = fit.point(
            [
                -Dwelling::HALF_OPENING,
                0.,
                kit::RADIUS - Dwelling::LEAF_INSET,
            ],
            kit::FRONT,
        );
        Self {
            id,
            home,
            fit: *fit,
            hinge: Vec3::from_array(hinge),
            leaf: Paint::default(),
            lights: Paint::default(),
            panes: Paint::default(),
        }
    }

    pub(crate) fn surface<'a>(
        &'a mut self,
        face: &kit::Face,
        wall: &'a mut Paint,
    ) -> &'a mut Paint {
        let frame = face.control & 0xe0;
        if frame != kit::FRONT && !kit::RETURNS.contains(&frame) {
            return wall;
        }
        let points = &face.points[..face.len()];
        // Seven boards, backing, glazing, wear, straps and pull all sit
        // within the two jambs, below the lintel and behind the arch.
        let moves = frame == kit::FRONT
            && points.iter().all(|&[x, y, z]| {
                x.abs() <= Dwelling::HALF_OPENING
                    && (0. ..=2.118).contains(&y)
                    && (kit::RADIUS - 0.19..=kit::RADIUS + 0.05).contains(&z)
            });
        let glazed = face.control & kit::MATERIAL == 0 && face.len() == 4 && pane(points, frame);
        match (moves, glazed) {
            (true, true) => &mut self.lights,
            (true, false) => &mut self.leaf,
            (false, true) => &mut self.panes,
            _ => wall,
        }
    }

    pub(crate) fn finish(&mut self, wall: &mut Paint) -> Result<(), &'static str> {
        let home = self.home;
        let [x, sill, z] = self.fit.point([0., 0., kit::RADIUS], kit::FRONT);
        if self.leaf.points.is_empty()
            || self.panes.len() + self.lights.len() == 0
            || home.door.dist(wire::p(x, z)) > 0.001
            || (home.sill - sill).abs() > 0.001
            || self.fit.out != home.outward
        {
            return Err("household and fitted doorway disagree");
        }
        let right = v(self.fit.right.x, 0., self.fit.right.z);
        let inside = v(-home.outward.x, 0., -home.outward.z);
        let foot = v(x, home.floor, z);
        // Trim the bottom of the boards to swing just above the floor.
        let gap = home.floor + 0.005;
        for point in &mut self.leaf.points {
            point[1] = point[1].max(gap);
        }
        // A solid back and two ledges become visible when the door swings.
        let back = foot + inside * (Dwelling::LEAF_INSET + 0.026);
        self.leaf.surface(8);
        self.leaf.slab(
            back + Vec3::Y * 1.017,
            right * 1.119,
            Vec3::Y * 2.022,
            inside * 0.038,
            0x4f3328,
        );
        for y in [0.31, 1.38] {
            self.leaf.slab(
                back + inside * 0.038 + Vec3::Y * y,
                right * 1.06,
                Vec3::Y * 0.118,
                inside * 0.043,
                0x634535,
            );
        }
        room(wall, home, foot, right, inside);
        Ok(())
    }
}

// The kit places thin panes in a reveal on all four elevations. Exclude
// the full-height dark backing, painted shutters and objects on shop tables.
fn pane(points: &[kit::Point], frame: u8) -> bool {
    let axis = if frame == kit::RETURNS[0] || frame == kit::RETURNS[2] {
        0
    } else {
        2
    };
    let depth = points[0][axis];
    let mut low = f32::INFINITY;
    let mut high = f32::NEG_INFINITY;
    for q in points {
        if q[axis] != depth {
            return false;
        }
        low = low.min(q[1]);
        high = high.max(q[1]);
    }
    (0.09..0.15).contains(&(kit::RADIUS - depth.abs()))
        && low >= 0.98
        && high <= 2.02
        && high - low >= 0.20
}

// The kit has no concealed backs. Close the view through the opening
// with a shadowed return, boarded floor and low woven sleeping mat.
fn room(b: &mut Paint, h: Dwelling, foot: Vec3, right: Vec3, inside: Vec3) {
    let rear = h.depth(h.bed) + Dwelling::BED_WIDTH * 0.5 + 0.12;
    let run = rear - Dwelling::INNER_EDGE;
    let center = foot + inside * (Dwelling::INNER_EDGE + run * 0.5);
    let width = Dwelling::BED_LENGTH + 0.20;
    let y = Vec3::Y;
    b.surface(4);
    b.slab(
        center - y * 0.032,
        right * width,
        y * 0.045,
        inside * run,
        0x291d1b,
    );
    for i in 0..9 {
        let plank = width / 9.;
        b.slab(
            center + right * (plank * (i as f32 - 4.)) - y * 0.012,
            right * (plank - 0.005),
            y * 0.024,
            inside * run,
            if i % 2 == 0 { 0x634232 } else { 0x6c4935 },
        );
    }
    b.surface(2);
    for sign in [-1., 1.] {
        b.slab(
            center + right * (sign * (width * 0.5 + 0.04)) + y * 1.11,
            right * 0.08,
            y * 2.32,
            inside * (run + 0.1),
            0x674e3d,
        );
    }
    b.slab(
        foot + inside * rear + y * 1.11,
        right * width,
        y * 2.32,
        inside * 0.05,
        0x483631,
    );
    b.slab(
        center + y * 2.2,
        right * width,
        y * 0.06,
        inside * run,
        0x30201a,
    );
    b.surface(7);
    let rest = foot + inside * h.depth(h.bed);
    b.slab(
        rest + y * (Dwelling::BED_MAT * 0.5),
        right * Dwelling::BED_LENGTH,
        y * Dwelling::BED_MAT,
        inside * Dwelling::BED_WIDTH,
        0x855c39,
    );
    b.slab(
        rest - right * 0.17 + y * (Dwelling::BED_TOP - 0.017),
        right * (Dwelling::BED_LENGTH - 0.38),
        y * 0.034,
        inside * (Dwelling::BED_WIDTH - 0.03),
        0x713833,
    );
    b.slab(
        rest + right * (Dwelling::BED_LENGTH * 0.5 - Dwelling::PILLOW_INSET)
            + y * (0.5 * (Dwelling::BED_MAT + Dwelling::PILLOW_TOP)),
        right * 0.31,
        y * (Dwelling::PILLOW_TOP - Dwelling::BED_MAT),
        inside * 0.63,
        0xc1a376,
    );
    b.surface(0);
}
