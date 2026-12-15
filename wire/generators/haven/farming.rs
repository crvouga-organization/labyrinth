//! A field needs a whole dry parcel and a practical trip for a laden cart.
use super::survey::point;
use super::survey::{BLOCKED, H, Land, Sum, W};
use wire::{
    P, harbor,
    haven::FIELD_HALF,
    husbandry::journey,
    p,
    region::STEP,
    terrain::{self, town},
};

// The half-metre navigation mesh allows diagonal steps in open country.
// A handcart enters on the crop aisle, never across planted rows.
fn octile(a: P, b: P) -> f32 {
    let d = b - a;
    d.x.abs().max(d.z.abs()) + (std::f32::consts::SQRT_2 - 1.) * d.x.abs().min(d.z.abs())
}

struct Delivery {
    exit: P,
    from_home: f32,
    to_mill: f32,
    winding: f32,
}
impl Delivery {
    fn at(land: &Land) -> Self {
        let seed = land.seed;
        let exit = point(land.start);
        let homes = (0..town::plots(seed).len()).filter(|&i| {
            town::household(seed, i)
                .is_some_and(|h| h.residents > 0 && h.work == town::Trade::Grain)
        });
        let from_home = homes
            .map(|i| octile(town::door(seed, i), exit))
            .reduce(f32::min)
            .unwrap_or(0.);
        let to_mill = octile(exit, town::door(seed, terrain::MILL));
        // Measure detour on the community's historical freight path. This is
        // available before lanes, standing crops, trees and live foot traffic.
        let route = town::route(seed);
        let distance = route.windows(2).map(|p| p[0].dist(p[1])).sum::<f32>();
        let direct = route[0].dist(*route.last().unwrap());
        let winding = (distance / direct.max(1.)).max(1.);
        Self {
            exit,
            from_home,
            to_mill,
            winding,
        }
    }

    fn forecast(&self, centre: P) -> f32 {
        let approach = [-FIELD_HALF.z, FIELD_HALF.z]
            .into_iter()
            .map(|z| octile(self.exit, centre + p(0., z)))
            .fold(f32::INFINITY, f32::min);
        let aisle = approach + FIELD_HALF.z;
        journey::seconds(
            self.from_home * self.winding + aisle,
            aisle + self.to_mill * self.winding,
        )
    }
}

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
    let mut distant = Vec::new();
    let delivery = Delivery::at(land);
    for z in Z + 1..H - Z - 1 {
        for x in X + 1..W - X - 1 {
            let i = z * W + x;
            if risk.over(i, X, Z) == 0 {
                let work = toil.over(i, X, Z) + 6 * i64::from(haul[i]);
                // A forecast that runs past sunset can only be an alternative
                // to a viable field. Recheck the exact final routes downstream.
                let late = delivery.forecast(point(i)) >= journey::DAYLIGHT;
                if late {
                    distant.push((work, i));
                } else {
                    plots.push((work, i));
                }
            }
        }
    }
    // A measured town path can overestimate detours on undeveloped ground.
    // In that case only a successfully verified actual day will be accepted.
    if plots.is_empty() {
        plots = distant;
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
