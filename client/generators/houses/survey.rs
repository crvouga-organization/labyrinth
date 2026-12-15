//! Workshop only. Choose fitted shells and census wear before shipping.
//! One survey services both meshes, the art gallery and contact checks.
use super::reader::*;
use wire::{
    Block, P, p,
    terrain::{self, SPACING, town},
};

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
    let pier = wire::harbor::pier(world);
    let landing = p(pier.center.x, pier.center.z + pier.half.z);
    let haul = route.dist(landing) + (fit.sill - pier.top).max(0.) * 2.7;
    let salt = fit.sill - sea < 3.2 || haul < 29.;
    let court = route.dist(wire::inlet::site(world).market) < 11.5;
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
}
/// Houses retain their work bays across changes of tenant. An abandoned
/// trading address closes its outdoor counter, leaving the warehouse.
pub fn address(seed: u64, i: usize) -> (Fit, Trade, usize) {
    let lot = &town::plots(seed)[i];
    let mut fit = Fit::survey(lot, town::door(seed, i), |q| {
        wire::region::height(seed, q.x, q.z)
    });
    let site = match i {
        terrain::MILL => {
            fit.hand = 1.;
            Site::Mill
        }
        terrain::INN => Site::Inn,
        _ => Site::Ordinary,
    };
    let (default, style) = select(&fit, site, seed, wire::harbor::SEA, |q| town::wear(seed, q));
    let use_now = town::household(seed, i);
    let trade = if site != Site::Ordinary {
        default
    } else if use_now.is_some_and(|h| h.residents == 0) {
        Trade::Store
    } else {
        let founding = town::trade(seed, i);
        let present = use_now.map_or(founding, |h| h.work);
        let wide = fit.width - JAMB > 1.23;
        let tall = fit.height > 3.55;
        match present {
            town::Trade::Fish if tall && (style == 0 || !wide) => Trade::NetLoft,
            town::Trade::Fish if wide && town::stall(seed).dist(fit.center) < 13. => Trade::Fish,
            town::Trade::Fish => Trade::Smoke,
            town::Trade::Market if wide && style == 0 => Trade::Cooper,
            town::Trade::Market if wide && tall => Trade::Sail,
            town::Trade::Grain if use_now.is_some_and(|h| h.stores > 0) => Trade::Store,
            town::Trade::Garden if !tall => Trade::Cottage,
            _ if founding == town::Trade::Garden => Trade::Home,
            _ => default,
        }
    };
    (fit, trade, style)
}
