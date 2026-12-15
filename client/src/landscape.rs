use super::*;
use std::f32::consts::TAU;
pub fn terrain(m: &Layout) -> Paint {
    let mut b = Paint::default();
    let mut d = Dice(stream(m.seed, 701));
    // Broad strokes vary in both hue and value. Path edges feather into the orchard.
    let ground = |x: f32, z: f32| v(x, height(z), z);
    let distance = |x: f32, z: f32| {
        let mut dist = x.abs();
        if z < 8. {
            dist = (x - 0.32 * (z * 0.8).sin()).abs()
        }
        if z > 10. && z < 26. {
            dist = 0.
        }
        if z > 26. && z < 39. {
            dist = dist.min((x - m.side * 2.7).abs() + ((z - 33.).abs() - 3.).max(0.))
        }
        dist
    };
    for j in 16..112 {
        for i in -28..28 {
            let corner = |i: i32, j: i32| {
                let x = i as f32 * 0.5;
                let z = j as f32 * 0.5;
                let a = (x * 6.13 + z * 3.28).sin();
                let h = (x * 1.25 + z * 0.87).sin() * 0.45
                    + (x * 0.52 - z * 1.5).cos() * 0.36
                    + a * 0.19;
                let l = distance(x, z) + h * 0.38;
                let c = if z >= 8. && z < 26. {
                    0xad9a7f
                } else if l < 1.14 {
                    0xd39c64
                } else if l < 1.6 {
                    0xb6a152
                } else if l < 2.2 {
                    0x99a346
                } else {
                    0x739248
                };
                (ground(x + a * 0.12, z), tint(c, 1. + h * 0.13))
            };
            let ((a, r), (e, s), (f, t), (g, u)) = (
                corner(i, j),
                corner(i + 1, j),
                corner(i + 1, j + 1),
                corner(i, j + 1),
            );
            b.face(&[a, e, f, g], &[r, s, t, u], Y);
        }
    }
    let open = |x: f32, z: f32| {
        let pt = p(x, z);
        let d = pt - m.plate;
        !wire::MILL_RACE.contains(pt, 0.32)
            && !m.blocks.iter().any(|a| a.contains(pt, 0.16))
            && d.x.abs().max(d.z.abs()) > m.half_plate + 0.14
            && pt.dist(m.food) > 0.5
    };
    for _ in 0..3600 {
        let x = d.between(-9., 9.);
        let z = d.between(8., 54.);
        if !open(x, z) {
            continue;
        }
        let q = ground(x, z);
        let edge = distance(x, z);
        if edge < 1.42 || z > 8. && z < 26. {
            let s = d.between(0.02, 0.20);
            let c = d.pick(&[0xe1b37b, 0x997052, 0xbf8b5a, 0xb99176, 0xecbc84]);
            let u = X * s;
            let w = (ground(x, z + s * 0.48) - q) * d.between(0.55, 1.);
            let a = q + Y * 0.008;
            b.face(
                &[
                    a - u,
                    a + w - u * 0.38,
                    a + w * 0.65 + u * 0.74,
                    a + u,
                    a - w * 0.6,
                ],
                &[c],
                Y,
            );
        } else {
            grasses(&mut b, &mut d, q, (edge - 1.34).clamp(0.2, 1.));
        }
    }
    for (i, a) in m.blocks.iter().enumerate() {
        if a.center.z < 8. || a.center.x.abs() > 14. {
            continue;
        }
        // A new flower shouldn't rearrange the stone courses or the other trees.
        stone(
            &mut b,
            &mut Dice(stream(m.seed, 800 + i as u64)),
            a,
            &m.blocks,
        );
    }
    for _ in 0..65 {
        let x = d.between(-9., 9.);
        let z = d.between(26., 53.);
        if distance(x, z) > 2.25 && open(x, z) {
            flower(&mut b, &mut d, ground(x, z))
        }
    }
    b
}

// Keep the masked canopy out of the opaque ground pass. The per-tree
// streams are independent of the flower and stone placement above.
pub(super) fn trees(m: &Layout) -> Paint {
    let mut b = Paint::default();
    for (i, (x, y, z, s)) in [
        // Shade the kitchen plot from its western corner, clear of the stall.
        (-6.68, 0., -56.48, 0.89),
        (4., 0., -60.1, 1.02),
        // Above the kitchen plot, leaving the public lane clear below the crown.
        (1.24, 0., -73.15, 1.09),
        (8.2, 0., -65.4, 1.32),
        (-5.4, 0., -49.4, 0.86),
        (4.8, 0., -46.97, 0.92),
        (-6.8, 2.8, 29.55, 1.18),
        (m.width - 0.56, 2.8, 38.82, 1.13),
        (3.8, 2.8, 48., 1.17),
        (-5.4, 2.8, 53.1, 1.12),
    ]
    .into_iter()
    .enumerate()
    {
        if z < 0. {
            let z = z - wire::COUNTRY;
            super::woodland::tree(
                &mut b,
                stream(m.seed, 900 + i as u64),
                v(x, wire::ground(x, z), z),
                s * 5.9,
                2,
            );
            continue;
        }
        tree(
            &mut b,
            &mut Dice(stream(m.seed, 900 + i as u64)),
            v(x, if z < 8. { wire::ground(x, z) } else { y }, z),
            s,
        );
    }
    b
}

fn radial(a: f32) -> Vec3 {
    v(a.cos(), 0., a.sin())
}

// The same wind combs the meadow in streaks. Broad drifts alternate with cropped turf.
fn grasses(b: &mut Paint, d: &mut Dice, q: Vec3, verge: f32) {
    let wave = (q.z * 1.97 + 1.8 * (q.x * 0.83 + q.z).sin()).cos();
    let h = (0.18 + wave * 0.081) * verge * d.between(0.7, 1.32);
    let wind = X * 0.54 + Z * (0.43 * wave);
    let c = if wave > 0.13 { 0xbac555 } else { 0x9fb256 };
    let side = radial(d.r() * TAU);
    for i in 0..5 {
        let foot = q + side * (i as f32 - 2.) * 0.068 + Z * d.between(-0.084, 0.084);
        let u = radial(i as f32 * 2.4 + q.x);
        let w = u.cross(Y) * d.between(0.014, 0.033);
        let length = h * d.between(0.76, 1.4);
        let bend = foot + (Y * 0.66 + u * 0.25 + wind * 0.16) * length;
        let tip = foot + (Y * 0.9 + u * 0.57 + wind) * length;
        b.face(
            &[foot - w, foot + w, bend + w * 0.64, bend - w * 0.64],
            &[0x526934, 0x697f3c, c, c],
            Y,
        );
        b.face(
            &[bend - w * 0.64, bend + w * 0.64, tip],
            &[c, c, tint(c, 1.12)],
            Y,
        );
    }
}

fn leaf(b: &mut Paint, a: Vec3, tip: Vec3, w: Vec3, color: u32) {
    let mid = a.lerp(tip, 0.43) + Y * w.length() * 0.55;
    b.face(
        &[a, mid + w, tip, mid - w],
        &[0x294d43, color, tint(color, 1.22), tint(color, 0.86)],
        Y,
    );
}

pub fn flower(b: &mut Paint, d: &mut Dice, q: Vec3) {
    // The planters share a random stream with the cottages. Take a fixed three draws.
    let length = d.between(0.31, 0.68);
    let toward = radial(d.r() * TAU);
    let kind = d.r();
    let mut detail = Dice(d.0);
    let top = q + Y * length + toward * (0.25 * length);
    let stalk = top - q;
    for side in [X, Z] {
        b.face(
            &[
                q - side * 0.011,
                q + side * 0.011,
                top + side * 0.007,
                top - side * 0.007,
            ],
            &[0x324940, 0x456840, 0x8caa43, 0x8caa43],
            side.cross(Y),
        );
    }
    for i in 0..4 {
        let a = q + stalk * (0.3 + i as f32 * 0.12);
        let u = radial(i as f32 * 2.4 + q.x * 8.);
        leaf(
            b,
            a,
            a + u * length * 0.36 + Y * 0.08,
            u.cross(Y) * 0.045,
            if i < 2 { 0x518157 } else { 0x81a14c },
        );
    }
    // Orange trumpets, pale star flowers and the taller wine-red spires.
    let (petals, c) = if kind < 0.40 {
        (5, 0xf4773a)
    } else if kind < 0.67 {
        (7, 0xffefb8)
    } else if kind < 0.83 {
        (5, 0xfca827)
    } else {
        (4, 0xba4359)
    };
    let radius = detail.between(0.052, 0.108);
    let axis = (Y * 0.63 + toward * 0.66 - Z * 0.38).normalize();
    let right = axis.cross(Y).normalize();
    let up = axis.cross(right);
    for i in 0..petals {
        let a = TAU * (i as f32 + kind) / petals as f32;
        let u = (right * a.cos() + up * a.sin()) * radius;
        let w = (up * a.cos() - right * a.sin()) * radius * (1.9 / petals as f32);
        let rim = top + axis * (if petals == 7 { 0.018 } else { 0.041 });
        b.face(
            &[
                top,
                rim + u * 0.61 - w,
                rim + u * 0.98 - w * 0.53,
                rim + u * 0.91 + w * 0.66,
                rim + u * 0.61 + w,
            ],
            &[0xa44222, c, tint(c, 1.24), tint(c, 1.13), c],
            axis,
        );
    }
    b.oval(
        top + axis * 0.021,
        Vec3::splat(0.024),
        if petals == 7 { 0xd57a31 } else { 0xffda67 },
        4,
    );
    if petals == 4 {
        for i in 1..4 {
            let base = top - stalk * i as f32 * 0.12;
            let u = radial(i as f32 * 2.39);
            let w = u.cross(Y) * 0.033;
            let e = base + u * 0.078 + Y * 0.06;
            b.face(
                &[base, e - w, e + Y * 0.042, e + w],
                &[0x682f4c, c, 0xff927c, c],
                u,
            );
        }
    }
}

// Orchard trees lean away from masonry. Fork each leader at a different height so that
// daylight can still break through under the crown and light the inhabitants.
fn tree(b: &mut Paint, d: &mut Dice, q: Vec3, s: f32) {
    let lane = q.z > 0. && q.z < 8.;
    let inward = -X * q.x.signum();
    let rise = if lane { 0.36 } else { 0. };
    let knee = q + (inward * 0.09 + Y * 0.87 + Z * 0.12) * s;
    let fork = q + (-inward * 0.14 + Y * (1.57 + rise) - Z * 0.083) * s;
    let head = fork + (inward * 0.31 + Y * 1.24 + Z * 0.14) * s;
    for (a, e, r0, r1) in [
        (q, knee, 0.31, 0.213),
        (knee, fork, 0.23, 0.17),
        (fork, head, 0.178, 0.103),
    ] {
        b.spar(a, e, s * r0, s * r1, 0x613b37, 8);
        // Long broken planes of ash-grey bark catching the side light.
        for i in 0..5 {
            let u = radial(i as f32 * 1.257);
            let w = u.cross(Y) * s * 0.053;
            let from = a + u * (r0 * s);
            let to = e + u * (r1 * s);
            b.face(
                &[from - w, from + w, to],
                &[0x714537, 0x835943, 0x573b36],
                u,
            );
        }
    }
    for i in 0..5 {
        let u = radial(i as f32 * 1.257);
        b.spar(
            q + Y * (0.47 * s),
            q + (u * 0.64 - Y * 0.04) * s,
            0.154 * s,
            0.056 * s,
            0x614039,
            5,
        );
    }
    let green = d.pick(&[0x799d48, 0x80a440, 0x729945]);
    let angle = if lane { 0.25 } else { d.r() * TAU };
    let edge = match q.z {
        _ if lane => v(0.71, 1., 0.38),
        z if z < 0. || z > 52. || (38. ..40.).contains(&z) => v(1., 1., 0.29),
        z if z > 46. => v(0.49, 1., 1.),
        _ => Vec3::ONE,
    };
    for (i, (azimuth, spread, lift, r)) in [
        (0., 1.16, 1.26, 0.82),
        (-1.04, 1.46, 1.76, 0.93),
        (1.27, 1.51, 1.64, 0.87),
        (2.78, 1.37, 1.55, 0.94),
        (-2.14, 1.53, 2.34, 0.98),
        (0.56, 1.18, 2.44, 1.04),
        (1.96, 0.52, 2.94, 1.01),
    ]
    .into_iter()
    .enumerate()
    {
        let a = azimuth + angle;
        let u = inward * a.cos() + Z * a.sin();
        let from = fork.lerp(head, 0.14 * i as f32);
        let out = u * spread * edge;
        let middle = from + (out * 0.51 + Y * 0.39) * s;
        let tip = fork + (out + Y * (lift + d.between(-0.13, 0.14))) * s;
        b.spar(from, middle, s * 0.132, s * 0.085, 0x5d3c32, 6);
        b.spar(middle, tip, s * 0.092, s * 0.049, 0x684336, 5);
        crown(b, d, tip, s * r, green, edge);
        if i % 2 == 0 {
            let bud = tip + (u.cross(Y) * 0.78 - Y * 0.22) * s * edge;
            b.spar(middle, bud, s * 0.045, s * 0.024, 0x594035, 5);
            crown(b, d, bud, s * 0.55, green, edge);
        }
    }
}

// Paint a cool underside, a broken lip of new growth and irregular sunlit ridges.
// Each hanging spray grows from the same lip rather than floating outside a solid.
fn crown(b: &mut Paint, d: &mut Dice, q: Vec3, radius: f32, green: u32, stretch: Vec3) {
    let offset = d.r() * TAU;
    let n = 11;
    let rim: [_; 11] = std::array::from_fn(|i| {
        let u = radial(offset + TAU * i as f32 / n as f32);
        let p = u * d.between(0.82, 1.16) * stretch;
        q + (p + Y * d.between(-0.18, 0.09)) * radius
    });
    let peak = q + (radial(offset) * 0.21 + Y * 0.62) * radius * stretch;
    let foot = q - Y * 0.39 * radius;
    for i in 0..n {
        let a = rim[i];
        let e = rim[(i + 1) % n];
        let mid = a.lerp(e, 0.55);
        let u = (mid - q).normalize();
        let w = u.cross(Y).normalize();
        let c = tint(green, d.between(0.89, 1.09));
        let shelf = mid + (Y * 0.28 - u * 0.17) * radius;
        b.face(&[a, e, foot], &[0x547343, 0x4a7249, 0x224642], -Y);
        b.face(&[a, e, shelf], &[0x63854a, c, tint(c, 1.14)], u + Y);
        b.face(&[a, shelf, peak], &[c, tint(c, 1.19), 0xbec74c], Y);
        b.face(&[shelf, e, peak], &[tint(c, 1.19), c, 0xbec74c], Y);
        let outer = mid + (u * 0.116 - Y * d.between(0.07, 0.31)) * radius;
        b.face(&[a, e, outer], &[0x547546, c, tint(c, 0.8)], u);
        for j in 0..3 {
            let pos = if j == 2 {
                shelf.lerp(a, 0.45)
            } else {
                mid.lerp(outer, 0.68)
            };
            let edge =
                (w * (j as f32 - 0.89) * 0.27 + u * 0.13 - Y * d.between(0.01, 0.27)) * radius;
            leaf(
                b,
                pos,
                pos + edge,
                (w * 0.093 + Y * 0.041) * radius,
                if j == 2 { tint(c, 1.22) } else { c },
            );
        }
        if i == 2 || i == 7 {
            let tip = outer - Y * (0.087 * radius);
            let w = w * radius * 0.037;
            b.face(&[outer - w * 0.23, outer + w * 0.23, tip], &[0x5d6e33], u);
            b.oval(tip, v(0.057, 0.074, 0.057) * radius, 0xdc7833, 4);
        }
    }
}
fn stone(b: &mut Paint, d: &mut Dice, a: &Block, blocks: &[Block]) {
    let x = a.center.x;
    let z = a.center.z;
    let top = a.top;
    let low = height(z - a.half.z) - 0.32;
    let color = if z < 12. {
        0xdeb276
    } else if z < 26. {
        0x868681
    } else {
        0xbf9d78
    };
    let q = v(x, 0., z);
    let hw = a.half.x;
    let hz = a.half.z;
    b.block(
        q + Y * (top + low) * 0.5,
        v(hw * 2., top - low, hz * 2.),
        tint(color, 0.68),
    );
    for (u, n, length, depth) in [(X, Z, hw, hz), (Z, X, hz, hw)] {
        for sign in [-1., 1.] {
            let normal = n * sign;
            let mid = q + normal * depth;
            if mid.x.abs() > 12. || mid.z > 55. {
                continue;
            }
            // Only face a wall above the adjoining block. Rapier and the solid core
            // retain the original volume, including portions buried in the next wall.
            let adjacent = |from: Vec3, to: Vec3| {
                let test = |b: &Block, q: Vec3| {
                    let pt = q + normal * 0.19;
                    b.contains(p(pt.x, pt.z), 0.001)
                };
                blocks
                    .iter()
                    .filter(|b| test(b, from) && test(b, to))
                    .map(|b| b.top)
                    .fold(low, f32::max)
            };
            let mut y = adjacent(mid - u * length, mid + u * length);
            if y >= top {
                continue;
            }
            while y < top - 0.03 {
                let h = (top - y).min(d.between(0.45, 0.92));
                let mut l = -length;
                while l < length - 0.04 {
                    let w = (length - l).min(d.between(0.74, 2.18));
                    let c = tint(
                        color,
                        d.between(0.84, 1.11) * if y < low + 0.4 { 0.73 } else { 1. },
                    );
                    if adjacent(mid + u * l, mid + u * (l + w)) >= y + h {
                        l += w;
                        continue;
                    }
                    let p = mid
                        + u * (l + w * 0.5)
                        + Y * (y + h * 0.5)
                        + normal * d.between(0.035, 0.102);
                    let rx = w * 0.5 - 0.012;
                    let ry = h * 0.5 - 0.012;
                    let cut = d.between(0.022, 0.094).min(rx * 0.6).min(ry * 0.6);
                    let corners = [
                        (-rx + cut, -ry),
                        (rx - cut, -ry),
                        (rx, -ry + cut),
                        (rx, ry - cut),
                        (rx - cut, ry),
                        (-rx + cut, ry),
                        (-rx, ry - cut),
                        (-rx, -ry + cut),
                    ]
                    .map(|(s, t)| p + u * s + Y * t);
                    b.face(
                        &corners,
                        &[tint(c, 0.89), tint(c, 0.9), c, c, c, c, c, c],
                        normal,
                    );
                    for i in 0..8 {
                        let s = corners[i];
                        let t = corners[(i + 1) % 8];
                        let deep = |r: Vec3| r - normal * 0.13 + (r - p) * 0.026;
                        b.face(&[s, t, deep(t), deep(s)], &[c], (s + t) * 0.5 - p);
                    }
                    if d.r() < 0.42 {
                        let p = p + normal * 0.004 + u * d.between(-rx * 0.55, rx * 0.55);
                        b.face(
                            &[
                                p - u * rx * 0.36,
                                p + u * rx * 0.23 + Y * 0.035,
                                p + u * rx * 0.34 - Y * 0.015,
                                p - Y * 0.041,
                            ],
                            &[tint(c, 0.92)],
                            normal,
                        );
                    }
                    l += w;
                }
                y += h;
            }
            for _ in 0..(length * 2.) as usize {
                let root = mid + u * d.between(-length, length) + Y * top + normal * 0.16;
                let count = d.between(1., 17.) as usize;
                for j in 0..count {
                    let r = root + u * (j as f32 * 0.66).sin() * 0.085 - Y * j as f32 * 0.14;
                    let c = d.pick(&[0x425c43, 0x607337, 0x8b993e]);
                    b.face(
                        &[
                            r + Y * 0.1,
                            r - u * 0.15,
                            r - Y * 0.24 + normal * 0.09,
                            r + u * 0.1,
                        ],
                        &[c, c, tint(c, 1.22), c],
                        normal,
                    );
                }
            }
        }
    }
    b.block(
        q + Y * (top + 0.095),
        v(hw * 2. + 0.24, 0.21, hz * 2. + 0.24),
        tint(color, 1.05),
    );
}
