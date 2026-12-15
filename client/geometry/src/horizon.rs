//! Meters in survey space. One texel per square metre, centered on whole
//! survey vertices. Positive Z points uphill. Do not include moving props.
pub const WIDTH: usize = 512;
pub const ROWS: usize = 320;
pub const SOUTH: i32 = -186;
pub const WEST: i32 = -(WIDTH as i32 / 2);
pub const SUN: [f32; 3] = [-10., 7.5, -5.5];
pub const RANGE: f32 = 112.;
pub const BYTES: usize = WIDTH * ROWS * 2;
pub const FORMAT: &[u8; 8] = b"MILLd102";

/// One shared address for the visible sky and mineral survey.
pub fn index(q: wire::P) -> Option<usize> {
    let x = (q.x.round() as i32 - WEST) as usize;
    let z = (q.z.round() as i32 - SOUTH) as usize;
    (x < WIDTH && z < ROWS).then(|| z * WIDTH + x)
}
