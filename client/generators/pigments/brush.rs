//! Work on a torus. Continuous washes use fractions of a repeat, laid strokes
//! use texels and wrap their whole footprint, including the bristle tips.
use super::{N, Tile};
use glam::{Vec2, Vec4, vec2, vec4};

pub fn ramp(a: f32, b: f32, x: f32) -> f32 {
    let t = ((x - a) / (b - a)).clamp(0., 1.);
    t * t * (3. - 2. * t)
}

pub fn tone(paint: Vec4, value: f32) -> Vec4 {
    paint * vec4(value, value, value, 1.)
}

pub fn phase(x: f32) -> f32 {
    x - x.floor()
}

pub fn cycle(x: f32) -> f32 {
    // Smooth periodic arc with no dependence on host trigonometry.
    1. - 2. * ramp(0., 0.5, (phase(x) - 0.5).abs())
}

// Never advance one material's (or mark family's) stream to draw another.
#[derive(Clone, Copy)]
pub struct Brush(pub u64);
impl Brush {
    pub fn fork(self, tag: u64) -> Self {
        Self(wire::stream(self.0, tag))
    }

    pub fn unit(self) -> f32 {
        (self.0 >> 40) as f32 / 16777216.
    }

    pub fn pick(&mut self, lo: f32, hi: f32) -> f32 {
        *self = self.fork(53);
        lo + (hi - lo) * self.unit()
    }

    pub fn point(&mut self) -> Vec2 {
        vec2(self.pick(0., N as f32), self.pick(0., N as f32))
    }

    pub fn direction(&mut self) -> Vec2 {
        loop {
            let d = vec2(self.pick(-1., 1.), self.pick(-1., 1.));
            if (0.01..=1.).contains(&d.length_squared()) {
                return d.normalize();
            }
        }
    }

    pub fn cell(self, x: i32, y: i32, nx: i32, ny: i32) -> Self {
        self.fork((x.rem_euclid(nx) + nx * y.rem_euclid(ny)) as u64 + 1)
    }

    // Signed pigment variation. The integer grid wraps even for warped,
    // negative coordinates. The two axes can have different fibre lengths.
    pub fn wash(self, p: Vec2, nx: i32, ny: i32) -> f32 {
        let p = p * vec2(nx as f32, ny as f32);
        let ij = p.floor().as_ivec2();
        let f = p - p.floor();
        let t = f * f * (3. - 2. * f);
        let row = |y| {
            let v = |x| self.cell(x, y, nx, ny).unit();
            v(ij.x) * (1. - t.x) + v(ij.x + 1) * t.x
        };
        2. * (row(ij.y) * (1. - t.y) + row(ij.y + 1) * t.y) - 1.
    }
}

impl Tile {
    fn index(x: i32, y: i32) -> usize {
        x.rem_euclid(N as i32) as usize + N * y.rem_euclid(N as i32) as usize
    }

    pub fn at(&self, p: Vec2) -> Vec4 {
        self.0[Self::index(p.x.floor() as i32, p.y.floor() as i32)]
    }

    // A local frame for a stroke, chip or deposit. The caller paints in
    // [-1,1] along the half-axis and across its perpendicular radius.
    pub fn stamp(&mut self, center: Vec2, axis: Vec2, radius: f32, ink: impl Fn(Vec2, &mut Vec4)) {
        let along = axis / axis.length_squared();
        let across = axis.normalize().perp() / radius;
        let extent = axis.abs() + axis.normalize().perp().abs() * radius;
        let lo = (center - extent).floor().as_ivec2();
        let hi = (center + extent).ceil().as_ivec2();
        for y in lo.y..hi.y {
            for x in lo.x..hi.x {
                let d = vec2(x as f32 + 0.5, y as f32 + 0.5) - center;
                let q = vec2(d.dot(along), d.dot(across));
                if q.abs().max_element() <= 1. {
                    ink(q, &mut self.0[Self::index(x, y)]);
                }
            }
        }
    }

    pub fn stroke(&mut self, center: Vec2, axis: Vec2, radius: f32, color: Vec4, opacity: f32) {
        self.stamp(center, axis, radius, |q, ink| {
            let tip = q.x * q.x;
            let edge = (q.y + 0.12 * tip).abs() + 0.83 * tip;
            let body = ramp(1., 0.32, edge) * (0.86 - 0.14 * q.x);
            *ink = ink.lerp(color, body * opacity);
        });
    }
}
