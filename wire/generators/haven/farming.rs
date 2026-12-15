//! A field needs a whole dry parcel and a practical trip for a laden cart.
use super::survey::{BLOCKED, H, Land, Sum, W};
use wire::{harbor, haven::FIELD_HALF, region::STEP};

const X: usize = (FIELD_HALF.x / STEP) as usize;
const Z: usize = (FIELD_HALF.z / STEP) as usize;

/// Compare whole sites before committing to the pond basin. Keep alternatives
/// available where the best hollow competes with productive loam.
pub fn candidates(land: &Land, haul: &[u32]) -> Vec<(i64, usize)> {
    let risk = Sum::from(|i| {
        let s = land.cells[i];
        i64::from(
            s.reserved
                || i == land.start
                || haul[i] == BLOCKED
                || s.grade > 0.54
                || s.y < harbor::SEA + 0.55,
        )
    });
    let toil = Sum::from(|i| {
        let s = land.cells[i];
        let effort = s.grade * s.grade * 11.
            + 0.4 * (s.moisture - 0.58).abs()
            + 0.6 * (1. - s.fertility)
            + 1.6 * s.flood.powi(2)
            + if s.ridge { 1. } else { 0. };
        (effort * 1000.).round() as i64
    });
    let mut plots = Vec::new();
    for z in Z + 1..H - Z - 1 {
        for x in X + 1..W - X - 1 {
            let i = z * W + x;
            if risk.over(i, X, Z) == 0 {
                plots.push((toil.over(i, X, Z) + 6 * i64::from(haul[i]), i));
            }
        }
    }
    plots.sort_unstable();
    assert!(
        !plots.is_empty(),
        "island {} has no connected arable parcel ({} reachable vertices)",
        land.seed,
        haul.iter().filter(|&&d| d != BLOCKED).count()
    );
    plots
}

#[test]
fn no_flooded_plot_survives_the_summed_area_test() {
    let i = W * (H / 2) + W / 2;
    for d in [0, X, X + Z * W, W * Z] {
        let risk = Sum::from(|j| i64::from(j == i + d || j == i - d));
        assert_eq!(risk.over(i, X, Z), if d == 0 { 1 } else { 2 });
        assert_eq!(risk.over(i + 2 * X + 1, X, Z), 0);
    }
}
