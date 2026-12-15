//! A house starts with two wall plates and a street door. The width left
//! between posts sets the lights. Deep lots trade through one of those bays.
//! Coordinates are metres along the wall, up, then out into the lane.
use super::*;

const OAK: u32 = 0x73402d;
const END: u32 = 0x492b26;
const IRON: u32 = 0x31252a;
const GLASS: u32 = 0x243741;
const HONEY: u32 = 0xe4a551;
const LINEN: u32 = 0xffe9bb;

// Address the decisions independently. Adding another strap to a shutter
// should not change which household sells out of its window.
fn draw(seed: u64, key: u64) -> f32 {
    let mut n = seed ^ key.wrapping_mul(0x9e3779b97f4a7c15);
    n = (n ^ (n >> 30)).wrapping_mul(0xbf58476d1ce4e5b9);
    n = (n ^ (n >> 27)).wrapping_mul(0x94d049bb133111eb);
    ((n ^ (n >> 31)) >> 40) as f32 / 16777216.
}

fn wash(c: u32, amount: f32) -> u32 {
    let ch = |i: u32| ((((c >> i) & 255) as f32 * amount).min(255.) as u32) << i;
    ch(16) | ch(8) | ch(0)
}

// Paint a flush detail. Reserve real thickness for things that cast shadow.
fn paint(b: &mut Facade, [x, y, d]: [f32; 3], w: f32, h: f32, c: u32) {
    let (l, r, a, z) = (x - w * 0.5, x + w * 0.5, y - h * 0.5, y + h * 0.5);
    b.face(&[[l, a, d], [r, a, d], [r, z, d], [l, z, d]], c);
}

pub fn facade(b: &mut Facade, lot: Lot) {
    let Lot {
        half,
        height: h,
        seed,
        sage,
        downhill,
    } = lot;
    let stain = match (sage, draw(seed, 1) < 0.5) {
        (true, true) => 0x28605c,
        (true, false) => 0x395668,
        (false, true) => 0x983b29,
        (false, false) => 0x486058,
    };
    let loft = h > 4.;
    let trade = if (downhill && half > 2.3) || half > 2.9 {
        if draw(seed, 2) < 0.5 { -1. } else { 1. }
    } else {
        0.
    };
    let tie = if loft { 2.73 } else { h - 0.23 };
    let jamb = 0.58 + draw(seed, 3) * 0.10;
    let arched = !downhill && (sage || loft);
    let inner = jamb + 0.18;
    let outer = half - 0.18;
    let span = outer - inner;
    let rail = if downhill { 0.54 } else { 0.37 };

    b.slab([0., tie, 0.092], [2. * half, 0.16, 0.16], END);
    b.slab([0., tie + 0.079, 0.166], [2. * half, 0.033, 0.072], OAK);
    for side in [-1., 1.] {
        let x = side * (inner + outer) * 0.5;
        b.slab(
            [side * (half - 0.072), h * 0.5, 0.075],
            [0.16, h, 0.147],
            OAK,
        );
        // The downhill foot rotted out. A sloping oak scarf, pegged twice,
        // lets the old post keep carrying the wall plate.
        if side == if draw(seed, 4) < 0.5 { -1. } else { 1. } {
            let u = side * (half - 0.072);
            let y = rail + 0.34 + draw(seed, 5) * 0.61;
            b.face(
                &[
                    [u - 0.079, 0., 0.152],
                    [u + 0.079, 0., 0.152],
                    [u + 0.079, y + 0.24, 0.152],
                    [u - 0.079, y, 0.152],
                ],
                0x99603c,
            );
            for sign in [-1., 1.] {
                paint(b, [u, y + 0.12 + sign * 0.11, 0.156], 0.039, 0.042, END);
            }
        }
        b.slab(
            [side * (inner - 0.067), tie * 0.5, 0.071],
            [0.117, tie, 0.122],
            END,
        );
        // The splash course rises downstream. Runoff shadows the sill ends.
        let width = half - inner + 0.04;
        let center = side * (half - width * 0.5 - 0.08);
        paint(b, [center, rail * 0.5, 0.049], width, rail, 0x756051);
        for row in 0..2 {
            let mut l = center - width * 0.5;
            for i in 0..4 {
                let v = draw(seed, 32 + row * 4 + i + if side > 0. { 8 } else { 0 });
                let r = if i == 3 {
                    center + width * 0.5
                } else {
                    l + width * (0.19 + 0.093 * v)
                };
                paint(
                    b,
                    [(l + r) * 0.5, rail * (0.25 + 0.5 * row as f32), 0.054],
                    r - l - 0.011,
                    rail * 0.5 - 0.016,
                    wash(0xb49576, 0.84 + v * 0.31),
                );
                l = r;
            }
        }
        b.slab(
            [center, rail + 0.028, 0.081],
            [width, 0.077, 0.117],
            if downhill { 0x926b4d } else { OAK },
        );
        if !loft {
            b.beam(
                [side * (half - 0.08), tie - 0.52, 0.083],
                [side * (half - 0.61), tie, 0.083],
                0.105,
                OAK,
            );
        }
        let counter = trade == side;
        let broad = counter || (half > 2.5 && side < 0.);
        let w = span * if broad { 0.88 } else { 0.63 };
        let sill = if counter {
            0.90
        } else if downhill {
            1.12
        } else {
            0.98
        };
        for sign in [-1., 1.] {
            let p = x + sign * w * 0.48;
            b.face(
                &[
                    [p - 0.07, sill, 0.009],
                    [p + 0.025, rail + 0.05, 0.009],
                    [p + 0.091, sill, 0.009],
                ],
                if sage { 0xcc995e } else { 0xe2b980 },
            );
        }
        window(b, x, sill, w, stain, counter);
        if counter {
            stall(b, x, w, stain, lot);
        } else if !broad {
            let width = span * 0.142;
            for sign in [-1., 1.] {
                let q = x + sign * (w * 0.5 + width * 0.5 + 0.028);
                b.slab([q, sill + 0.535, 0.097], [width, 1.07, 0.075], stain);
                for j in 0..7 {
                    paint(
                        b,
                        [q, sill + 0.136 + j as f32 * 0.131, 0.14],
                        width * 0.78,
                        0.035,
                        wash(stain, 0.66),
                    );
                }
                for y in [0.08, 0.98] {
                    b.slab([q, sill + y, 0.15], [width + 0.02, 0.044, 0.033], END);
                }
            }
        }
        if !counter && (side < 0. || trade < 0.) {
            garden(b, x, sill, w, seed);
        }
    }
    door(b, jamb, arched, stain, seed);
    if loft {
        upper(b, lot, tie, stain);
    } else if tie > 3.03 {
        b.slab([0., 2.805, 0.06], [1.49, 0.25, 0.108], END);
        for i in -3..=3 {
            paint(b, [i as f32 * 0.20, 2.805, 0.117], 0.15, 0.17, GLASS);
            paint(b, [i as f32 * 0.20, 2.847, 0.12], 0.139, 0.062, 0x527175);
        }
    }
}

fn door(b: &mut Facade, r: f32, arch: bool, stain: u32, seed: u64) {
    b.slab([0., 1.072, 0.101], [2. * r + 0.09, 2.144, 0.17], IRON);
    let width = (2. * r - 0.064) / 7.;
    for i in -3..=3 {
        let u = i as f32 * width;
        let v = draw(seed, (i + 14) as u64);
        let c = wash(stain, 0.86 + v * 0.29);
        paint(b, [u, 1.072, 0.192], width - 0.009, 2.081, c);
        paint(
            b,
            [u + width * 0.44, 1.072, 0.194],
            0.009,
            2.077,
            wash(c, 1.33),
        );
        b.face(
            &[
                [u - 0.046, 0.045, 0.196],
                [u + 0.06, 0.045, 0.196],
                [u - 0.038 + 0.092 * v, 0.059 + v * v * 0.13, 0.196],
            ],
            wash(c, 1.20),
        );
    }
    for side in [-1., 1.] {
        let x = side * (r + 0.059);
        b.slab(
            [x, 1.08, 0.152],
            [0.126, 2.16, 0.192],
            if arch { 0xbc8456 } else { OAK },
        );
        b.slab([x, 0.143, 0.155], [0.184, 0.286, 0.238], 0xad8969);
        b.slab(
            [x, 2.092, 0.158],
            [0.204, 0.118, 0.26],
            if arch { 0xebb97b } else { END },
        );
    }
    // Tapered forged straps and a thumb latch. Old paint survives under
    // the iron while shoes have taken it off the bottom of the leaf.
    let hinge = if draw(seed, 7) > 0.5 { 1. } else { -1. };
    for y in [0.39, 1.74] {
        let x = hinge * (r - 0.235);
        b.slab([x, y, 0.208], [0.498, 0.067, 0.026], IRON);
        for dx in [-0.16, 0., 0.16] {
            paint(b, [x + dx, y, 0.224], 0.021, 0.021, 0xc58044);
        }
        let k = x - hinge * 0.25;
        b.face(
            &[
                [k - 0.06, y, 0.227],
                [k, y - 0.07, 0.227],
                [k + 0.06, y, 0.227],
                [k, y + 0.07, 0.227],
            ],
            IRON,
        );
    }
    let x = -hinge * (r - 0.164);
    b.slab([x, 1.01, 0.213], [0.109, 0.28, 0.027], END);
    b.slab([x, 1.05, 0.246], [0.048, 0.154, 0.066], 0xd38a3e);
    b.slab([x, 1.142, 0.265], [0.099, 0.051, 0.077], HONEY);
    if arch {
        // A shallow fanlight, voussoirs cut on an ellipse and one deep key.
        let rim = |i: usize, r: f32, d: f32| {
            let a = i as f32 * std::f32::consts::PI / 11.;
            [r * a.cos(), 2.132 + r * 0.50 * a.sin(), d]
        };
        for i in 0..11 {
            let k = i == 5;
            let outer = r + if k { 0.224 } else { 0.15 };
            b.face(
                &[
                    [0., 2.132, 0.105],
                    rim(i, r + 0.02, 0.105),
                    rim(i + 1, r + 0.02, 0.105),
                ],
                GLASS,
            );
            b.face(
                &[
                    rim(i, r, 0.24),
                    rim(i, outer, 0.24),
                    rim(i + 1, outer, 0.24),
                    rim(i + 1, r, 0.24),
                ],
                if k {
                    0xffd48d
                } else if i % 2 == 1 {
                    0xcf9256
                } else {
                    0xdfaa72
                },
            );
            if i % 2 == 1 {
                b.beam([0., 2.14, 0.156], rim(i, r, 0.156), 0.027, HONEY);
            }
        }
        b.slab([0., 2.147, 0.153], [r * 2., 0.059, 0.146], END);
    } else {
        b.slab([0., 2.223, 0.157], [2. * r + 0.41, 0.197, 0.284], OAK);
        b.slab([0., 2.34, 0.20], [2. * r + 0.475, 0.063, 0.363], END);
        // The local carpenter's sheaf, pared into the lintel with a gouge.
        for i in -2..=2 {
            let x = i as f32 * 0.105;
            b.face(
                &[
                    [x - 0.025, 2.167, 0.305],
                    [x + 0.025, 2.167, 0.305],
                    [x * 1.36, 2.287, 0.305],
                ],
                HONEY,
            );
        }
    }
}

fn window(b: &mut Facade, x: f32, sill: f32, w: f32, stain: u32, open: bool) {
    b.slab([x, sill + 0.535, 0.041], [w, 1.07, 0.077], END);
    paint(
        b,
        [x, sill + 0.54, 0.082],
        w - 0.105,
        0.951,
        if open { 0x36242a } else { GLASS },
    );
    b.slab([x, sill, 0.132], [w + 0.12, 0.098, 0.253], 0x965933);
    b.slab([x, sill + 1.06, 0.092], [w + 0.084, 0.11, 0.178], OAK);
    if open {
        return;
    }
    let panes = if w > 1.21 { 3 } else { 2 };
    let step = (w - 0.104) / panes as f32;
    for j in 0..panes {
        let u = x + (j as f32 + 0.5 - panes as f32 * 0.5) * step;
        let r = step * 0.5 - 0.016;
        let top = sill + 0.993;
        b.face(
            &[
                [u - r, top - 0.29, 0.086],
                [u + r, top - 0.417, 0.086],
                [u + r, top, 0.086],
                [u - r, top, 0.086],
            ],
            0x496874,
        );
        paint(b, [u, top - 0.068, 0.089], 2. * r, 0.034, 0x759593);
        if j > 0 {
            b.slab(
                [u - step * 0.5, sill + 0.53, 0.106],
                [0.04, 0.965, 0.05],
                0xc78950,
            );
        }
    }
    b.slab([x, sill + 0.676, 0.11], [w - 0.068, 0.046, 0.06], 0xbd7b43);
    // A low half-curtain leaves the upper lights clear to the sky.
    let folds = (w * 8.) as i32;
    let step = (w - 0.113) / folds as f32;
    for j in 0..folds {
        let u = x + (j as f32 + 0.5 - folds as f32 * 0.5) * step;
        let h = 0.35 + 0.036 * (j as f32 * 1.6).cos();
        paint(
            b,
            [u, sill + 0.056 + h * 0.5, 0.088],
            step,
            h,
            if j % 2 == 0 { 0xe4b276 } else { 0xf5d192 },
        );
        paint(b, [u, sill + 0.116, 0.091], step, 0.027, stain);
    }
}

fn stall(b: &mut Facade, x: f32, w: f32, stain: u32, lot: Lot) {
    let width = w + 0.12;
    b.slab([x, 0.913, 0.255], [width, 0.084, 0.469], OAK);
    for s in [-1., 1.] {
        let end = x + s * width * 0.43;
        b.beam([end, 0.601, 0.106], [end, 0.889, 0.41], 0.065, END);
        b.beam([end, 1.67, 0.093], [end, 1.93, 0.45], 0.041, OAK);
    }
    b.slab([x, 1.929, 0.448], [width, 0.044, 0.042], OAK);
    let stripes = if lot.downhill { 9 } else { 5 };
    for i in 0..stripes {
        let l = x - width * 0.5 + width * i as f32 / stripes as f32;
        let r = l + width / stripes as f32;
        let c = if i % 2 == 0 {
            stain
        } else if lot.height > 4. {
            HONEY
        } else {
            LINEN
        };
        b.face(
            &[
                [l, 1.947, 0.472],
                [r, 1.947, 0.472],
                [r, 2.199, 0.032],
                [l, 2.199, 0.032],
            ],
            c,
        );
        b.face(
            &[
                [l, 1.852, 0.472],
                [(l + r) * 0.5, 1.81, 0.472],
                [r, 1.852, 0.472],
                [r, 1.947, 0.472],
                [l, 1.947, 0.472],
            ],
            wash(c, 0.91),
        );
    }
    if !lot.downhill {
        // Strands of peppers dry in the open hatch above the harvest tray.
        b.slab([x, 1.014, 0.24], [w * 0.77, 0.114, 0.245], 0xb07a47);
        for i in 0..5 {
            let u = x + w * (i as f32 - 2.) * 0.151;
            let y = 1.39 + draw(lot.seed, 94 + i) * 0.20;
            paint(b, [u, (y + 1.94) * 0.5, 0.13], 0.013, 1.94 - y, 0xba9c71);
            for j in 0..4 {
                let t = y + 0.068 * j as f32;
                let d = 0.15 + j as f32 * 0.005;
                b.face(
                    &[
                        [u - 0.068, t + 0.032, d],
                        [u - 0.018, t - 0.088, d],
                        [u + 0.064, t + 0.057, d],
                    ],
                    if (i + j) % 2 == 0 { 0xe05b28 } else { 0xc53a21 },
                );
            }
        }
        return;
    }
    // Lidded flour crocks sit back behind the counter edge.
    for j in 0..3 {
        let u = x + (j as f32 - 1.) * 0.19;
        let h = [0.21, 0.283, 0.158][j];
        b.slab(
            [u, 0.955 + h * 0.5, 0.22],
            [0.15, h, 0.15],
            [0xab522c, 0x486667, 0xc27f44][j],
        );
        b.slab([u, 0.961 + h, 0.22], [0.164, 0.031, 0.164], HONEY);
    }
}

fn garden(b: &mut Facade, x: f32, y: f32, w: f32, seed: u64) {
    b.slab([x, y + 0.099, 0.239], [w, 0.167, 0.23], 0x904530);
    b.slab([x, y + 0.175, 0.239], [w + 0.052, 0.044, 0.27], 0xc06a3d);
    let count = (w * 11.) as u64;
    for i in 0..count {
        let u = x + w * ((i as f32 + 0.5) / count as f32 - 0.5);
        let top = y + 0.211 + draw(seed, i + 60) * 0.217;
        let d = 0.32 + i as f32 * 0.002;
        let lean = 0.22 * (draw(seed, i + 86) - 0.5);
        let a = u + lean;
        b.face(
            &[
                [u - 0.038, y + 0.155, d],
                [u + 0.044, y + 0.155, d],
                [a, top, d],
            ],
            if i % 2 == 0 { 0x586331 } else { 0x858331 },
        );
        if i % 3 != 0 {
            b.face(
                &[
                    [a - 0.051, top, d + 0.004],
                    [a, top - 0.044, d + 0.004],
                    [a + 0.048, top, d + 0.004],
                    [a, top + 0.06, d + 0.004],
                ],
                if i % 3 == 1 { 0xe6542b } else { 0xffb733 },
            );
        }
    }
}

fn upper(b: &mut Facade, lot: Lot, tie: f32, stain: u32) {
    let top = lot.height - 0.21;
    let h = top - tie;
    let y = tie + h * 0.5;
    b.slab([0., top, 0.084], [2. * lot.half, 0.138, 0.147], END);
    let r = if lot.downhill { 0.79 } else { 0.584 };
    for s in [-1., 1.] {
        let u = s * (r + 0.059);
        b.slab([u, y, 0.091], [0.136, h, 0.156], OAK);
        b.beam(
            [s * (lot.half - 0.08), tie + 0.092, 0.082],
            [u, top, 0.082],
            0.105,
            OAK,
        );
        if h > 1.4 {
            b.beam(
                [s * (lot.half - 0.08), top, 0.094],
                [u, tie + 0.092, 0.094],
                0.105,
                OAK,
            );
        }
    }
    b.slab([0., y, 0.063], [r * 2., h - 0.14, 0.105], IRON);
    for j in 0..10 {
        let u = (j as f32 - 4.5) * r * 0.2;
        paint(
            b,
            [u, y, 0.121],
            r * 0.185,
            h - 0.19,
            wash(stain, 0.87 + 0.31 * draw(lot.seed, j + 140)),
        );
    }
    for s in [-1., 1.] {
        for sign in [-1., 1.] {
            b.slab(
                [s * r * 0.5, y + sign * (h * 0.5 - 0.21), 0.146],
                [r - 0.025, 0.086, 0.047],
                OAK,
            );
        }
        b.beam(
            [s * (r - 0.052), tie + 0.22, 0.145],
            [s * 0.052, top - 0.22, 0.145],
            0.064,
            OAK,
        );
    }
    b.slab([0., tie + 0.08, 0.203], [2. * r + 0.328, 0.102, 0.402], OAK);
    for s in [-1., 1.] {
        b.beam([s * r, top, 0.13], [s * r, top, 0.43], 0.093, END);
    }
}
