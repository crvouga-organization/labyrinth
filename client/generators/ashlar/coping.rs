//! Eroded running coping. The distant mesh keeps both returns and the lip
//! of the most damaged joint, including its real cross-section normals.
use super::*;

#[derive(Clone, Copy)]
struct Section {
    x: f32,
    begins_stone: bool,
    skew: f32,
    crest: f32,
    cut: [f32; 2],
    bevel: [f32; 2],
}

impl Section {
    fn along(self, side: i8) -> f32 {
        self.x + self.skew * side as f32
    }

    fn ring(self, far: bool) -> [Corner; 6] {
        let flank = |i: usize, side| {
            let x = self.along(side);
            // The far face folds three light-catching bed edges into one
            // gradient. Retain their contribution across the detail switch.
            let foot = if far { (0, 0x3d4740) } else { (255, 0x564c39) };
            let rim = if self.crest < 0.35 {
                0xa2955c
            } else if i == 0 {
                0xc0aa74
            } else {
                0xb8a26e
            };
            [
                corner(x, side, 0., foot.0, 0., foot.1),
                corner(
                    x,
                    side,
                    0.,
                    255,
                    self.crest - self.cut[i],
                    if far { 0x806f4b } else { 0x948059 },
                ),
                corner(x, side, -self.bevel[i], 255, self.crest, rim),
            ]
        };
        let [a, b, c] = flank(0, -1);
        let [f, e, d] = flank(1, 1);
        [a, b, c, d, e, f]
    }
}

fn pigment(mut p: Corner, shade: f32) -> Corner {
    p.4 = p.4.map(|channel| (channel as f32 * shade) as u8);
    p
}

fn shell(mesh: &mut Vec<Face>, rows: &[Section], far: bool) {
    for pair in rows.windows(2) {
        let [a, b] = [pair[0].ring(far), pair[1].ring(far)];
        let seam = !far && pair[1].begins_stone;
        for (k, axis) in [-3, -3, 2, 3, 3].into_iter().enumerate() {
            let lip = k == 1 || k == 3;
            let wear = if lip {
                168
            } else if k == 2 {
                58
            } else {
                6
            };
            let mut points = [a[k], b[k], b[k + 1], a[k + 1]];
            if seam {
                points = points.map(|p| pigment(p, 0.61));
            } else {
                // The exposed arris is pale, the low, spalled edges collect fines.
                let edge = if lip { 1.07 } else { 1. };
                for (p, section) in points.iter_mut().zip([pair[0], pair[1], pair[1], pair[0]]) {
                    *p = pigment(*p, edge * (0.76 + 0.50 * section.crest));
                }
            }
            mesh.push((axis, if seam { 205 } else { 14 }, wear, 0, points));
        }
    }
    for (axis, row) in [(-1, rows[0]), (1, rows[rows.len() - 1])] {
        let [a, b, c, d, e, f] = row.ring(far);
        mesh.push((axis, 32, 10, 0, [a, f, e, b]));
        mesh.push((axis, 18, 76, 0, [b, e, d, c]));
    }
}

// Return the leaking joint for the plant growing in it, on the side with
// the deeper notch. No independent scatter pass for wall vegetation.
pub(super) fn fit(
    near: &mut Vec<Face>,
    far: &mut Vec<Face>,
    d: &mut Dice,
    length: f32,
    count: usize,
) -> (f32, i8, f32) {
    let spall = (d.r() * count as f32) as usize;
    let high = if spall == 0 { count - 1 } else { 0 };
    let mut start = -1.;
    let mut rows = Vec::with_capacity(2 * count);
    for i in 0..count {
        let last = i + 1 == count;
        let end = if last {
            1.
        } else {
            2. * (i as f32 + 1. + d.between(-0.23, 0.23)) / count as f32 - 1.
        };
        let loss = if spall == i {
            d.between(0.10, 0.285)
        } else {
            d.between(0., 0.055)
        };
        for x in [start, end] {
            let crest = if i == high && x.abs() == 1. {
                0.52
            } else {
                0.52 - loss - d.between(0., 0.038)
            };
            let mut bevel = || d.between(0.052, 0.163) + loss * d.r() * 0.38;
            let bevel = [bevel(), bevel()];
            let cut = bevel.map(|w| (w * d.between(0.55, 1.23)).min(crest - 0.055));
            rows.push(Section {
                x,
                begins_stone: x == start,
                skew: if x.abs() == 1. {
                    0.
                } else {
                    d.between(-0.19, 0.19) / length
                },
                crest,
                cut,
                bevel,
            });
        }
        start = end + d.between(0.093, 0.186) / length;
    }
    // The gap is only a few centimetres wide. The two arrises share the
    // lower stone's chip so shortening a run cannot twist a joint inside out.
    for pair in rows[1..].as_chunks_mut::<2>().0 {
        let lower = if pair[0].crest < pair[1].crest {
            pair[0]
        } else {
            pair[1]
        };
        for section in pair {
            section.skew = lower.skew;
            section.cut = lower.cut;
            section.bevel = lower.bevel;
        }
    }
    let joint = (1..rows.len() - 1)
        .step_by(2)
        .max_by(|&a, &b| {
            let fall = |i: usize| (rows[i].crest - rows[i + 1].crest).abs();
            fall(a).total_cmp(&fall(b))
        })
        .unwrap();
    let left = rows[joint];
    let right = rows[joint + 1];
    let trough = if left.crest < right.crest {
        left
    } else {
        right
    };
    // A split coping loses one corner before the whole stone gives way.
    // The surviving tip breaks the silhouette and the slant catches light.
    if count == 3 {
        let lo = rows[spall * 2];
        let hi = rows[spall * 2 + 1];
        let f = if lo.crest < hi.crest { 0.34 } else { 0.66 };
        let mut split = Section {
            x: lo.x + f * (hi.x - lo.x),
            begins_stone: false,
            skew: 0.,
            crest: (lo.crest.max(hi.crest) + 0.09).min(0.49),
            cut: [0.08, 0.08],
            bevel: [0.08, 0.08],
        };
        let side = usize::from(trough.cut[1] > trough.cut[0]);
        split.cut[side] = 0.20;
        split.bevel[side] = 0.28;
        rows.insert(spall * 2 + 1, split);
    }
    shell(near, &rows, false);
    shell(far, &[rows[0], trough, rows[rows.len() - 1]], true);
    let side = if trough.cut[0] > trough.cut[1] { -1 } else { 1 };
    (
        trough.along(side),
        side,
        trough.crest - trough.cut[0].max(trough.cut[1]),
    )
}
