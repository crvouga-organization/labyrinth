//! Houses are pre-tessellated once, not per survey. Shared with the offline
//! fixtures and contact sheet. The production compiler is independent.

pub const MAGIC: &[u8; 8] = b"MILLh002";
pub const BYTE_LIMIT: usize = 2_000_000;
pub const TRIANGLE_LIMIT: usize = 3200;
pub const DISTANT_LIMIT: usize = 420;
pub const RADIUS: f32 = 2.6;
pub const PLATE: f32 = 3.6;
pub const FOOT: f32 = -2.4;
pub const JAMB: f32 = 0.76;
pub const TIE: f32 = 2.36;

pub type Point = [f32; 3];

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Trade {
    Mill,
    Inn,
    NetLoft,
    Fish,
    Cooper,
    Sail,
    Smoke,
    Home,
    Cottage,
    Store,
}

pub const TRADES: [Trade; 10] = [
    Trade::Mill,
    Trade::Inn,
    Trade::NetLoft,
    Trade::Fish,
    Trade::Cooper,
    Trade::Sail,
    Trade::Smoke,
    Trade::Home,
    Trade::Cottage,
    Trade::Store,
];
pub const STYLES: usize = 2;
const COUNT: usize = TRADES.len() * STYLES * 2;

// All vertices are signed millimetres plus three sRGB bytes. One control
// byte per face keeps the material, vertex count and fitting frame together.
pub const TRIANGLE: u8 = 0x10;
pub const FRONT: u8 = 0x20;
pub const ROOF: u8 = 0x40;
pub const WING: u8 = 0x60;
pub const RETURNS: [u8; 3] = [0x80, 0xa0, 0xc0];
pub const VERTEX: usize = 9;
pub const MATERIAL: u8 = 0x0f;
pub const MASONRY: u8 = 3;

#[derive(Clone, Copy, Debug)]
pub struct Face {
    pub control: u8,
    pub points: [Point; 4],
    pub colors: [u32; 4],
}
impl Face {
    pub fn len(&self) -> usize {
        if self.control & TRIANGLE == 0 { 4 } else { 3 }
    }

    pub fn area_ok(&self) -> bool {
        let [a, b, c, d] = self.points;
        let edge = |b: Point| [b[0] - a[0], b[1] - a[1], b[2] - a[2]];
        let cross =
            |[x, y, z]: Point, [u, v, w]: Point| [y * w - z * v, z * u - x * w, x * v - y * u];
        let first = cross(edge(b), edge(c));
        let second = if self.len() == 4 {
            cross(edge(c), edge(d))
        } else {
            first
        };
        // Both triangles of a fan must face the same way, also after snapping.
        first.iter().zip(second).map(|(p, q)| p * q).sum::<f32>() > 1e-13
    }
}

pub struct Kit<'a>([&'a [u8]; COUNT]);

impl<'a> Kit<'a> {
    /// Payload after wire::content::read has checked the header, cap and hash.
    pub fn read(mut body: &'a [u8]) -> Result<Self, &'static str> {
        if body.len() > BYTE_LIMIT - 40 {
            return Err("oversized house bank");
        }
        let mut entries = [&[][..]; COUNT];
        for (index, entry) in entries.iter_mut().enumerate() {
            let (size, rest) = body.split_first_chunk::<4>().ok_or("missing house")?;
            let size = u32::from_le_bytes(*size) as usize;
            (*entry, body) = rest.split_at_checked(size).ok_or("short house")?;
            let mut triangles = 0;
            let mut bytes = *entry;
            while let Some((&control, rest)) = bytes.split_first() {
                if control & 0xe0 == 0xe0 || control & MATERIAL > 8 {
                    return Err("unknown house material or flags");
                }
                let count = if control & TRIANGLE == 0 { 4 } else { 3 };
                triangles += count - 2;
                bytes = rest.get(count * VERTEX..).ok_or("short house face")?;
            }
            let limit = if index % 2 == 0 {
                TRIANGLE_LIMIT
            } else {
                DISTANT_LIMIT
            };
            if !(12..=limit).contains(&triangles) {
                return Err("bad house triangle count");
            }
            for face in Faces(entry) {
                let above_tie = matches!(face.control & 0xe0, ROOF | WING);
                if !face.area_ok()
                    || face.points[..face.len()].iter().any(|&[x, y, z]| {
                        x.abs() > 3.6
                            || z.abs() > 3.9
                            || !(FOOT..=7.9).contains(&y)
                            || (above_tie && y < TIE)
                    })
                {
                    return Err("invalid house geometry");
                }
            }
        }
        if !body.is_empty() {
            return Err("trailing house bytes");
        }
        Ok(Self(entries))
    }
    pub fn faces(&self, trade: Trade, style: usize) -> Faces<'a> {
        Faces(self.0[2 * (trade as usize * STYLES + style)])
    }
    pub fn distant(&self, trade: Trade, style: usize) -> Faces<'a> {
        Faces(self.0[2 * (trade as usize * STYLES + style) + 1])
    }
}

pub struct Faces<'a>(&'a [u8]);
impl Iterator for Faces<'_> {
    type Item = Face;
    fn next(&mut self) -> Option<Face> {
        let (&control, rest) = self.0.split_first()?;
        let mut face = Face {
            control,
            points: [[0.; 3]; 4],
            colors: [0; 4],
        };
        let (points, rest) = rest.split_at(face.len() * VERTEX);
        for (i, bytes) in points.as_chunks::<VERTEX>().0.iter().enumerate() {
            let coord = |j| i16::from_le_bytes([bytes[j], bytes[j + 1]]) as f32 / 1000.;
            face.points[i] = [coord(0), coord(2), coord(4)];
            face.colors[i] = u32::from_be_bytes([0, bytes[6], bytes[7], bytes[8]]);
        }
        self.0 = rest;
        Some(face)
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Site {
    Mill,
    Inn,
    Ordinary,
}

/// Select baked stock using the plot, its access, and historic traffic.
/// Sample beyond the private doorstep, which is worn at every address.
pub fn select(
    fit: &Fit,
    site: Site,
    world: u64,
    sea: f32,
    wear: impl Fn(P) -> f32,
) -> (Trade, usize) {
    let address = ((fit.center.x * 100.).round() as i32 as u32 as u64) << 32
        | ((fit.center.z * 100.).round() as i32 as u32 as u64);
    let key = wire::stream(world, address);
    let route = fit.center + fit.out * (fit.depth + 1.85) + fit.right * fit.offset;
    let traffic = 0.5 * wear(route)
        + 0.25 * (wear(route + fit.right * 1.23) + wear(route - fit.right * 1.23));
    // A near bench can serve the quay even above the spray line. Approximate
    // the loaded carry by straight-line metres plus 2.7 m per metre climbed.
    let pier = wire::harbor::PIER;
    let landing = p(pier.center.x, pier.center.z + pier.half.z);
    let haul = route.dist(landing) + (fit.sill - pier.top).max(0.) * 2.7;
    let salt = fit.sill - sea < 3.2 || haul < 29.;
    let court = route.dist(wire::terrain::MARKET) < 11.5;
    // Reserve the doorway, two hand-width posts and a useful counter.
    let generous = fit.width - JAMB > 1.23;
    let dry = fit.height > 3.55;
    let choice = (key >> 8) % 10;
    let trade = match site {
        Site::Mill => Trade::Mill,
        Site::Inn => Trade::Inn,
        Site::Ordinary if dry && salt && choice < 6 => Trade::NetLoft,
        Site::Ordinary if generous && traffic > 0.40 && choice < 7 => {
            if salt || (court && choice < 4) {
                Trade::Fish
            } else {
                Trade::Cooper
            }
        }
        Site::Ordinary if dry && generous && choice >= 7 => Trade::Sail,
        Site::Ordinary if salt && choice >= 6 => Trade::Smoke,
        Site::Ordinary if salt || (fit.depth > fit.width * 1.04 && traffic < 0.34) => Trade::Store,
        Site::Ordinary if generous && (choice == 3 || (court && choice == 9)) => Trade::Cooper,
        Site::Ordinary if fit.height < 3.28 || (!generous && choice < 4) => Trade::Cottage,
        Site::Ordinary => Trade::Home,
    };
    (trade, key as usize % STYLES)
}

use wire::{Block, P, p, terrain::SPACING};

/// A Block remains axis aligned. The approach selects the outward normal,
/// its lateral component locates the opening. All other measurements are m.
#[derive(Clone, Copy, Debug)]
pub struct Fit {
    pub center: P,
    pub out: P,
    pub right: P,
    pub width: f32,
    pub depth: f32,
    pub sill: f32,
    pub height: f32,
    pub foot: f32,
    pub offset: f32,
    pub hand: f32,
    /// Measured rise of the lower openings on +u, rear and -u walls.
    pub bank: [f32; 3],
}

impl Fit {
    pub fn survey(lot: &Block, access: P, ground: impl Fn(P) -> f32) -> Self {
        let delta = access - lot.center;
        let (out, width, depth) = if delta.x.abs() - lot.half.x > delta.z.abs() - lot.half.z {
            (p(delta.x.signum(), 0.), lot.half.z, lot.half.x)
        } else {
            (p(0., delta.z.signum()), lot.half.x, lot.half.z)
        };
        let right = p(out.z, -out.x);
        let offset = delta.dot(right);
        let opening = lot.center + out * depth + right * offset;
        let sill = [-0.5, 0., 0.5]
            .map(|u| ground(opening + right * u))
            .into_iter()
            .fold(f32::NEG_INFINITY, f32::max)
            + 0.065;

        // The lowest corner alone misses gullies midway along the wall. Bound
        // every triangle touching the skirt (including the projecting doorstep)
        // by its grid vertices. A linear triangle cannot dip below those.
        let lo = lot.center - lot.half - p(0.34, 0.34);
        let hi = lot.center + lot.half + p(0.34, 0.34);
        let grid = |a: f32, b: f32| (a / SPACING).floor() as i32..=(b / SPACING).ceil() as i32;
        let mut low = sill;
        let mut bank = [0f32; 3];
        for i in grid(lo.x, hi.x) {
            for j in grid(lo.z, hi.z) {
                let at = p(i as f32 * SPACING, j as f32 * SPACING);
                let d = at - lot.center;
                if (lot.half.x - d.x.abs()).min(lot.half.z - d.z.abs()) <= SPACING {
                    let y = ground(at);
                    low = low.min(y);
                    let u = d.dot(right);
                    let v = d.dot(out);
                    // Keep the first hatch opening at least a hand above
                    // the bank. Use the whole lower bay, including returns.
                    for (slot, clearance) in
                        [width - u, depth + v, width + u].into_iter().enumerate()
                    {
                        if (-0.66..=SPACING).contains(&clearance) {
                            bank[slot] = bank[slot].max(y - sill - 0.54);
                        }
                    }
                }
            }
        }

        // Put the open shop on the more accessible side. Mirror its entire
        // frame, roof, weathering and joinery together, preserving winding.
        let grade = |u: f32| (ground(opening + right * u + out * 0.30) - sill).abs();
        let hand = if grade(-width * 0.62) < grade(width * 0.62) {
            -1.
        } else {
            1.
        };
        Self {
            center: lot.center,
            out,
            right,
            width,
            depth,
            sill,
            height: lot.top - sill,
            foot: low - 0.12,
            offset,
            hand,
            bank: bank.map(|rise| rise.min(1.17)),
        }
    }

    /// Keep the door and counter hardware human sized. Stretch the two
    /// remaining wall bays separately. Gables use the whole plate span.
    pub fn point(&self, [x, y, z]: Point, flags: u8) -> Point {
        let x = self.hand * x;
        let frame = flags & 0xe0;
        // Move the whole opening, including the jambs, latches and reveals.
        // Leave both structural ties and the masonry seat fixed.
        let y = if frame >= RETURNS[0] {
            let slot = ((frame - RETURNS[0]) >> 5) as usize;
            let rise = self.bank[if self.hand < 0. { 2 - slot } else { slot }];
            let blend = ((y - 0.42) / (0.67 - 0.42))
                .min((TIE - y) / (TIE - 0.67))
                .clamp(0., 1.);
            y + rise * blend
        } else {
            y
        };
        let fit = |u: f32, r: f32| {
            if u.abs() > RADIUS {
                u.signum() * (r + u.abs() - RADIUS)
            } else {
                u * r / RADIUS
            }
        };
        let (u, v) = if frame == FRONT {
            let side = x.signum();
            let u = if x.abs() <= JAMB {
                self.offset + x
            } else if x.abs() >= RADIUS {
                side * (self.width + x.abs() - RADIUS)
            } else {
                let t = (x.abs() - JAMB) / (RADIUS - JAMB);
                (self.offset + side * JAMB) * (1. - t) + side * self.width * t
            };
            (u, self.depth + (z - RADIUS))
        } else if frame == ROOF || frame == WING {
            // A pitch must be affine over its full run, overhang included.
            // Otherwise a course can sink through the continuous deck.
            (x * self.width / RADIUS, z * self.depth / RADIUS)
        } else {
            (fit(x, self.width), fit(z, self.depth))
        };
        let at = self.center + self.right * u + self.out * v;
        // Preserve the opening on shallow lots. Shorten the apron above the
        // door first. The top of the collision Block is the wall plate.
        let tie = TIE.min(self.height * 0.91);
        let altitude = if frame == ROOF {
            self.sill + self.height + (y - PLATE)
        } else if y == FOOT {
            self.foot.min(self.sill - 1.95)
        } else if y <= TIE {
            self.sill + y * (tie / TIE)
        } else if y < PLATE || frame == WING {
            self.sill + tie + (self.height - tie) * (y - TIE) / (PLATE - TIE)
        } else {
            self.sill + self.height + (y - PLATE)
        };
        [at.x, altitude, at.z]
    }

    pub fn place(&self, mut face: Face) -> Option<Face> {
        let n = face.len();
        // Omit whole stone faces guaranteed below every terrain triangle.
        if face.control & MATERIAL == MASONRY
            && face.points[..n]
                .iter()
                .all(|p| self.sill + p[1] < self.foot && p[1] != FOOT)
        {
            return None;
        }
        for p in &mut face.points[..n] {
            *p = self.point(*p, face.control);
        }
        if self.hand < 0. {
            face.points[1..n].reverse();
            face.colors[1..n].reverse();
        }
        Some(face)
    }
}
