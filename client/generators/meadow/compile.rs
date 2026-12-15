//! Fit a limited dictionary of wind-shaped grasses to each physical page.
//! No generator code is linked into either the authority or the game.
use lab_paint::bower;
mod land;
mod littoral;
mod stamps;
use crate::atlas::*;
use lab_paint::Dice;
use land::{Canopy, Soil};
use wire::{
    P, harbor, p,
    region::{self, CELLS, STEP, Tile},
    stream,
    valley::PAGES,
};

use region::sea_depth;

// Sawn joints beside working machinery are swept bare. Sediment and
// plants can colonise the rest of the court, especially the shaded edges.
fn swept(seed: u64, q: P) -> bool {
    use wire::valley::{gates, lock, wicket};
    let l = lock::site(seed);
    let r = q - l.plate;
    (r.x.abs() < lock::PAN + 1. && (-lock::RUN - 2.0..=lock::PAN + 1.).contains(&r.z))
        || [l.gate, l.shortcut, gates(seed)[0]].iter().any(|g| {
            let (along, side) = g.offset(q);
            along.abs() < 3.5 && side < g.half_width + 0.8
        })
        || wicket::sites(seed).iter().any(|w| w.center.dist(q) < 3.1)
}

fn dry(seed: u64, q: P) -> bool {
    let site = wire::haven::site(seed);
    !(wire::valley::works(seed, q) && swept(seed, q))
        && !region::detailed(seed, q.x, q.z)
        && sea_depth(seed, q) == 0.
        && !site.field(q)
        && wire::inlet::water(seed, q).is_none()
        && q.dist(harbor::beacon(seed)) > 2.4
        && (site.wet(q) == 0. || region::height(seed, q.x, q.z) >= site.water_y + 0.12)
}

// Each elementary cell has two constant slopes. Use exactly the same
// diagonal and root coordinates as the renderer and authority.
fn slope([a, b, c, d]: [f32; 4]) -> [f32; 2] {
    [b, c].map(|y| ((a - y).powi(2) + (d - y).powi(2)) / (STEP * STEP))
}

fn choose(
    seed: u64,
    base: P,
    heights: [f32; 4],
    soil: Soil,
    stamps: &[Stamp],
    entropy: u64,
    blooms: &mut usize,
) -> u16 {
    let center = base + p(0.5 * STEP, 0.5 * STEP);
    if region::detailed(seed, center.x, center.z)
        || (heights.iter().all(|y| *y < TIDE) && sea_depth(seed, center) > 0.)
    {
        return OMIT;
    }
    let ancient = wire::valley::works(seed, center);
    if ancient && (swept(seed, center) || soil.path + soil.shade * 0.44 + soil.wet * 0.23 < 1.64) {
        return PAVING;
    }
    let grade = slope(heights);
    if grade.iter().any(|&g| g > 1.) {
        return BEDROCK;
    }
    let mut dice = Dice(entropy);
    let key =
        soil.habitat(center) as usize * stamps::VARIANTS + entropy as usize % stamps::VARIANTS;
    let island = wire::haven::site(seed);
    // Inspect roots as well as stem centres in the footprint of the
    // terraces and around the detailed sites and water. A leaf can reach
    // into the next physical cell even where the stem is clear.
    let bank = center - island.pond;
    let border = heights.iter().any(|h| *h < harbor::SEA + 0.5)
        || bank.x.abs().max(bank.z.abs()) < wire::haven::BANK_SIDE as f32 + 2.
        || center.dist(island.farm) < wire::haven::FIELD_HALF.len() + 2.
        || center.z < wire::inlet::NORTH + STEP
        || (center.x.abs() < wire::valley::grid::EAST + 2.
            && (wire::valley::grid::SOUTH - 2. ..wire::valley::grid::NORTH + 2.)
                .contains(&center.z));
    let mut bits = (key as u16) << TUFTS;
    for (k, tuft) in stamps[key].iter().enumerate() {
        let draw = dice.r();
        let q = base + tuft.origin;
        let rise = grade[usize::from(tuft.origin.x <= tuft.origin.z)];
        let gravel = matches!(tuft.detail, Detail::Gravel);
        let threshold = if ancient {
            // In the works fine soil collects against cold stone. Let
            // broad-leaved ground cover take over from the drier grasses.
            let cover = (soil.path - 1.18) * 0.38 + soil.shade * 0.47 + soil.wet * 0.23;
            if gravel { 0.32 } else { cover.clamp(0., 0.76) }
        } else if gravel {
            0.53
        } else {
            (1. - soil.scour * 0.78) * (1. - soil.shade * 0.79)
        };
        // Larger grades shed soil. The seed of one clump is independent
        // of the success of its neighbours.
        if draw >= threshold * (1. - ((rise - 0.25) / 0.75).clamp(0., 1.))
            || (soil.path < 2.6 && (land::verge(seed, q) < 0.74 + draw * 0.88) != gravel)
            || (border && !dry(seed, q))
        {
            continue;
        }
        if !gravel
            && border
            && tuft
                .blades
                .iter()
                .flat_map(|b| b.feet(q))
                .any(|q| !dry(seed, q))
        {
            continue;
        }
        if let Detail::Blossom(_) = tuft.detail {
            if *blooms == 96
                || (border
                    && [p(0.009, 0.), p(0., 0.009)]
                        .into_iter()
                        .any(|v| !dry(seed, q + v) || !dry(seed, q - v)))
            {
                continue;
            }
            *blooms += 1;
        }
        bits |= 1 << k;
    }
    if bits & ROOTS == 0 { 0 } else { bits }
}

fn block(seed: u64, tile: Tile, cover: &Canopy, stamps: &[Stamp]) -> Option<[u8; BLOCK]> {
    let q = region::corner(tile);
    let point = |i: usize, j: usize| q + p(i as f32 * STEP, j as f32 * STEP);
    let heights: [[_; CELLS + 1]; CELLS + 1] = std::array::from_fn(|j| {
        std::array::from_fn(|i| {
            let at = point(i, j);
            let y = region::sample(seed, at.x, at.z);
            assert!(y.is_finite(), "non-finite height at {at:?} on page {seed}");
            y
        })
    });
    if heights.iter().flatten().all(|h| *h < TIDE)
        && sea_depth(seed, point(CELLS / 2, CELLS / 2)) > 0.
    {
        return None;
    }
    let mut bytes = [0; BLOCK];
    let soil: [[_; CELLS + 1]; CELLS + 1] = std::array::from_fn(|j| {
        std::array::from_fn(|i| {
            let at = point(i, j);
            let sample = Soil::at(seed, at, cover);
            let k = 4 * (j * (CELLS + 1) + i);
            bytes[k..k + 4].copy_from_slice(&sample.vertex(seed, at, heights[j][i]));
            sample
        })
    });
    let key = stream(stream(seed, tile.0 as u64), tile.1 as u64 ^ 674);
    let mut blooms = 0;
    // A coprime traversal spreads the 96-flower budget across the tile.
    for slot in 0..CELLS * CELLS {
        let k = slot * 173 % (CELLS * CELLS);
        let (i, j) = (k % CELLS, k / CELLS);
        let corners = [(j, i), (j, i + 1), (j + 1, i), (j + 1, i + 1)];
        let heights = corners.map(|(z, x)| heights[z][x]);
        let soil = Soil::center(corners.map(|(z, x)| soil[z][x]));
        let bits = choose(
            seed,
            point(i, j),
            heights,
            soil,
            stamps,
            stream(key, k as u64),
            &mut blooms,
        );
        let dest = VERTICES + k * 2;
        bytes[dest..dest + 2].copy_from_slice(&bits.to_le_bytes());
    }
    Some(bytes)
}

pub fn build() {
    let mut args = std::env::args().skip(1);
    let out = args.next().expect("output path");
    let source = args.next().expect("stamp seed").parse().expect("u64 seed");
    let stamps = stamps::forms(source);
    let mut bytes = MAGIC.to_vec();
    bytes.extend(GRID);
    bytes.extend([0; 4]);
    for stamp in &stamps {
        bincode::serialize_into(&mut bytes, stamp).unwrap();
    }
    let start = bytes.len();
    bytes[12..16].copy_from_slice(&((start - 16) as u32).to_le_bytes());
    bytes.resize(start + DIRECTORY, 0);
    let mut pages = Vec::new();
    let mut count = 0u16;
    for seed in 0..PAGES as u64 {
        let cover = Canopy::page(seed);
        let mut live = 0;
        let first = count;
        for z in NORTHING {
            for x in EASTING {
                let tile = (x, z);
                let Some(payload) = block(seed, tile, &cover, &stamps) else {
                    continue;
                };
                let at = start + index(seed, tile).unwrap();
                count += 1;
                bytes[at..at + 2].copy_from_slice(&count.to_le_bytes());
                live += payload[VERTICES..]
                    .chunks_exact(2)
                    .map(|k| (u16::from_le_bytes([k[0], k[1]]) & 0x1ff).count_ones())
                    .sum::<u32>();
                bytes.extend(payload);
            }
        }
        assert!(live > 0, "page {seed} has no plants or gravel");
        pages.push((live, seed, count - first));
    }
    bytes.extend(blake3::hash(&bytes).as_bytes());
    assert!(bytes.len() <= LIMIT, "meadow.pack exceeds {LIMIT} bytes");
    pages.sort();
    println!(
        "meadow {} bytes, {} surveyed tiles. Min / median / max cover (tufts including gravel, page, tiles) {:?} {:?} {:?}",
        bytes.len(),
        count,
        pages[0],
        pages[pages.len() / 2],
        pages.last().unwrap()
    );
    std::fs::write(out, bytes).unwrap();
}

#[cfg(test)]
mod tests;
