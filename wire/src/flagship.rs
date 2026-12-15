//! The home schooner stays at the outer end of the surveyed launch run.
//! All local dimensions are metres above or along the walking deck, +Z
//! towards the landing. The raised fittings leave the centre gangway open.
use crate::{Block, P, harbor, p};

pub const HALF: P = p(3.25, 10.5);
pub const SOCKET: P = p(1.62, 3.05);
pub const DRAFT: f32 = 1.20;
pub const UNDER_KEEL: f32 = 0.20;
pub const RAIL: f32 = 0.16;
pub const RAIL_TOP: f32 = 0.94;
pub const GANGWAY_HALF: f32 = 1.15;

/// Longitudinal station and outside half-beam. The final straight run is
/// the landing plank between the two bow cheeks. The stern has a transom.
pub const STATIONS: [(f32, f32); 17] = [
    (-HALF.z, 2.24),
    (-9.6, 2.5),
    (-8.4, 2.75),
    (-6.95, 2.96),
    (-5.1, 3.12),
    (-2.35, HALF.x),
    (1.5, HALF.x),
    (4.5, 3.14),
    (6., 2.98),
    (7., 2.78),
    (7.8, 2.54),
    (8.4, 2.29),
    (8.9, 2.04),
    (9.3, 1.79),
    (9.65, 1.55),
    (10., GANGWAY_HALF + RAIL),
    (HALF.z, GANGWAY_HALF + RAIL),
];

pub fn beam(z: f32) -> f32 {
    for pair in STATIONS.windows(2) {
        let [(a, left), (b, right)] = [pair[0], pair[1]];
        if z <= b {
            return left + (right - left) * ((z - a) / (b - a)).max(0.);
        }
    }
    GANGWAY_HALF + RAIL
}

/// Footprints shared by the shipwright, crew and cargo contacts. Heights
/// here are relative to the deck. The public fittings use absolute tops.
const fn local(center: P, half: P, top: f32) -> Block {
    Block { center, half, top }
}
pub const GALLERY: Block = local(p(-2.46, 3.35), p(0.37, 1.94), 1.56);
pub const CABIN: Block = local(p(0., -8.42), p(1.91, 1.56), 2.46);
pub const MASTS: [Block; 2] = [
    local(p(0., 0.85), p(0.25, 0.25), 11.95),
    local(p(0., -4.65), p(0.29, 0.29), 14.15),
];
pub const STORES: [Block; 2] = [
    local(p(-2.31, -1.85), p(0.54, 1.72), 1.23),
    local(p(2.31, -1.15), p(0.54, 1.54), 1.03),
];

pub fn origin(seed: u64) -> P {
    harbor::boat(seed, 0) - p(0., harbor::HALF.z + HALF.z)
}

pub fn deck(seed: u64) -> Block {
    local(origin(seed), HALF, harbor::DECK)
}

pub fn aboard(seed: u64, at: P) -> bool {
    let q = at - origin(seed);
    q.z.abs() <= HALF.z && q.x.abs() <= beam(q.z)
}

pub fn seat(seed: u64, slot: usize) -> P {
    let x = if slot.is_multiple_of(2) { -0.68 } else { 0.68 };
    origin(seed) + p(x, 4. + 1.6 * (slot / 2) as f32)
}

pub fn cradle(seed: u64) -> P {
    origin(seed) + SOCKET
}

/// The cap rail follows the true hull. Each collision strip extends from
/// the narrower end of that rail out to the edge of the rectangular floor,
/// closing the spare triangles beside the bow. The socket has its own grip.
pub fn fittings(seed: u64) -> impl Iterator<Item = Block> {
    let center = origin(seed);
    let transom = local(
        p(0., -HALF.z + RAIL * 0.5),
        p(STATIONS[0].1, RAIL * 0.5),
        RAIL_TOP,
    );
    let sides = STATIONS.windows(2).flat_map(|pair| {
        let (a, left) = pair[0];
        let (b, right) = pair[1];
        let inside = left.min(right) - RAIL;
        [-1., 1.].map(|s| {
            local(
                p(s * (HALF.x + inside) * 0.5, (a + b) * 0.5),
                p((HALF.x - inside) * 0.5, (b - a) * 0.5),
                RAIL_TOP,
            )
        })
    });
    [transom, CABIN, GALLERY]
        .into_iter()
        .chain(MASTS)
        .chain(STORES)
        .chain(sides)
        .map(move |b| local(center + b.center, b.half, harbor::DECK + b.top))
}

/// Offline soundings. Include the neighbouring vertices of every touched
/// seabed triangle, even the unoccupied corners of the deck envelope.
pub fn minimum_depth(seed: u64) -> f32 {
    let q = origin(seed);
    let step = crate::region::STEP;
    let span = |center: f32, half: f32| {
        ((center - half) / step).floor() as i32..=((center + half) / step).ceil() as i32
    };
    let mut least = f32::INFINITY;
    for row in span(q.z, HALF.z) {
        for column in span(q.x, HALF.x) {
            let at = p(column as f32 * step, row as f32 * step);
            least = least.min(crate::region::sea_depth(seed, at));
        }
    }
    least
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::{MAX, worlds};

    #[test]
    fn every_schooner_floats_and_matches_the_stern_of_the_launch() {
        for &seed in worlds::installed() {
            let boat = harbor::boat(seed, 0);
            let center = origin(seed);
            let depth = minimum_depth(seed);
            assert!(depth >= DRAFT + UNDER_KEEL, "world {seed} depth {depth}");
            let bow = center + p(0., HALF.z);
            assert_eq!(bow, boat - p(0., harbor::HALF.z));
            assert!(aboard(seed, bow) && harbor::aboard(bow, boat));
            assert!(!aboard(seed, bow + p(0., 0.02)));
            assert!(!aboard(seed, bow + p(HALF.x - 0.2, -0.05)));
            assert_eq!(deck(seed).top, harbor::DECK);
            let fixtures: Vec<_> = fittings(seed).collect();
            let clear = |q: P| aboard(seed, q) && !fixtures.iter().any(|b| b.contains(q, 0.36));
            for i in 0..MAX {
                let foot = seat(seed, i);
                assert!(clear(foot));
                assert!(foot.dist(cradle(seed)) > 0.9);
                for j in 0..i {
                    assert!(foot.dist(seat(seed, j)) > 0.9);
                }
            }
            // Two shoulder-width lanes and the carrier's turn towards
            // the socket. Keep a larger radius than the Tideglass itself.
            for i in 0..=26 {
                let z = HALF.z - i as f32 * 0.25;
                for x in [-0.56, 0., 0.56] {
                    assert!(clear(center + p(x, z)));
                }
            }
            for i in 0..=24 {
                let q = center + p(SOCKET.x * i as f32 / 24., SOCKET.z + 1.1);
                assert!(clear(q));
            }
            assert!(clear(cradle(seed)));
        }
    }
}
