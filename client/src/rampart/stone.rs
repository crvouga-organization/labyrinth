//! Fit a pair of baked surfaces to a surveyed solid. No path, camera or
//! simulation time influences either the pale rim or the sheltered cut.
use super::*;
use lab_paint::bedding::{ASHLAR_LIMIT, Corner, Face, Treatment, decode_ashlar};
use std::sync::OnceLock;
use wire::{Block, valley::lock::Site};

fn bank() -> &'static [Treatment] {
    static BANK: OnceLock<Vec<Treatment>> = OnceLock::new();
    BANK.get_or_init(|| {
        let bytes = wire::content::read(
            "ashlar",
            include_bytes!("../../../content/current/ashlar.pack"),
            b"MILLa001",
            ASHLAR_LIMIT,
        )
        .expect("verify ashlar.pack");
        decode_ashlar(&bytes).expect("validate ashlar.pack")
    })
}

fn bank_data() -> &'static [u8] {
    use std::borrow::Cow;
    static DATA: OnceLock<Cow<'static, [u8]>> = OnceLock::new();
    DATA.get_or_init(|| {
        wire::content::read(
            "bedding",
            include_bytes!("../../../content/current/bedding.pack"),
            bedding::MAGIC,
            bedding::LIMIT,
        )
        .expect("verify bedding.pack")
    })
    .as_ref()
}

pub(super) fn survey(seed: u64) -> &'static bedding::Page {
    use wire::worlds;
    static SURVEYS: [OnceLock<bedding::Page>; worlds::COUNT] =
        [const { OnceLock::new() }; worlds::COUNT];
    SURVEYS[worlds::slot(seed)]
        .get_or_init(|| bedding::read(bank_data(), seed).expect("read bedding.pack"))
}

pub(super) fn models() -> Result<Vec<[Paint; 2]>, &'static str> {
    bedding::arches::forms(bank_data())
}

pub(super) fn profiles(seed: u64) -> impl ExactSizeIterator<Item = bedding::Fit> + Clone {
    survey(seed).courses.iter().copied()
}

struct Fit {
    origin: Vec3,
    along: Vec3,
    normal: Vec3,
    depth: f32,
    rise: f32,
    profile: bedding::Fit,
}

impl Fit {
    fn new(r: &Block, profile: bedding::Fit, lock: &Site) -> Self {
        let (u, n, depth) = bedding::axes(r);
        let mut center = r.center;
        let mut span = u;
        // The winch stones own the face at the surveyed opening. Seat the
        // wall one 12 mm mortar joint behind them in both meshes. Moving
        // the centre half a joint keeps the opposite end registered.
        for gate in [&lock.gate, &lock.shortcut] {
            if abutment(gate, r).is_some() && u.dot(gate.outward) == 0. {
                let half_joint = u.unit() * 0.006;
                center = center + half_joint * u.dot(r.center - gate.center).signum();
                span = span - half_joint;
            }
        }
        Self {
            origin: v(center.x, profile.foot, center.z),
            along: v(span.x, 0., span.z),
            normal: v(n.x, 0., n.z),
            depth,
            rise: r.top - bedding::COPING - profile.foot,
            profile,
        }
    }

    fn point(&self, (x, z, y, mm, _): Corner) -> Vec3 {
        let u = x as f32 / 32767.;
        // At an overlap the leading face covers its neighbour's tail.
        // This 26 mm taper avoids coplanar panels even for identical cuts.
        let distance = self.depth - (1. + u) * 0.013 + (z.abs() - 500) as f32 * 0.001;
        self.origin
            + self.along * u
            + self.normal * (z.signum() as f32 * distance)
            + Y * (self.rise * (y as f32 / 255.) + mm as f32 * 0.001)
    }

    fn paint(&self, b: &mut Paint, mesh: &[Face]) {
        let growth = self.profile.growth;
        for &(axis, trap, wear, ivy, corners) in mesh {
            if ivy > growth {
                continue;
            }
            let direction = match axis.abs() {
                1 => self.along,
                2 => Y,
                _ => self.normal,
            } * axis.signum() as f32;
            let ps = corners.map(|c| self.point(c));
            let n = if corners[2] == corners[3] { 3 } else { 4 };
            // Same winding as Paint::face after the survey's Z reflection.
            // Set exposure per point so even a single far quad has a wet toe.
            let normal = (ps[1] - ps[0]).cross(ps[2] - ps[0]).normalize_or_zero();
            let flip = normal.dot(direction) < 0.;
            let normal = if flip { -normal } else { normal };
            let start = b.len() as u32;
            b.surface(if ivy == 0 { 9 } else { 0 });
            for (&q, &(x, z, level, _, mut rgb)) in ps[..n].iter().zip(&corners) {
                if ivy == 0 {
                    let flank = &self.profile.sides[usize::from(z > 0)];
                    let [left, mid, right] = flank.grade;
                    let end = if x > 0 { right } else { left };
                    let h = mid + (end - mid) * (x.abs() as f32 / 32767.);
                    let contact = (1. - (q.y - h) / 1.55).clamp(0., 1.);
                    let damp =
                        f32::from(flank.seep) / 255. * (0.16 + 0.60 * contact) + trap as f32 / 425.;
                    let tint = if level == 255 && axis == 2 {
                        flank.cap
                    } else if contact > 0.5 {
                        flank.foot
                    } else {
                        flank.cuts
                    };
                    for (value, k) in rgb.iter_mut().zip(tint) {
                        *value = ((u16::from(*value) * u16::from(k) + 64) >> 7).min(255) as u8;
                    }
                    b.exposure(contact, damp, wear as f32 / 255.);
                }
                let [red, green, blue] = rgb;
                let pigment = u32::from_be_bytes([0, red, green, blue]);
                b.point(q, normal, pigment);
            }
            for j in 1..n as u32 - 1 {
                let a = start + j;
                b.indices.extend(if flip {
                    [start, a, a + 1]
                } else {
                    [start, a + 1, a]
                });
            }
        }
    }
}

pub(super) fn place(
    r: &Block,
    profile: bedding::Fit,
    lock: &Site,
    near: &mut Paint,
    far: &mut Paint,
) {
    let (high, low) = &bank()[usize::from(profile.treatment)];
    let fit = Fit::new(r, profile, lock);
    fit.paint(near, high);
    fit.paint(far, low);
}

#[test]
fn water_changes_growth_without_moving_the_stone() {
    let r = &valley::walls(7)[0];
    let mut fit = Fit::new(r, survey(7).courses[0], &valley::lock::site(7));
    let draw = |fit: &Fit, mesh: &[Face]| {
        let mut paint = Paint::default();
        fit.paint(&mut paint, mesh);
        paint.points
    };
    for (near, far) in bank() {
        fit.profile.growth = 0;
        let stone = draw(&fit, near);
        let distant = draw(&fit, far);
        fit.profile.growth = 255;
        let green = draw(&fit, near);
        assert!(green.len() > stone.len() && green.starts_with(&stone));
        assert_eq!(draw(&fit, far), distant);
        fit.profile.growth = 0;
        assert_eq!(draw(&fit, near), stone);
    }
}
