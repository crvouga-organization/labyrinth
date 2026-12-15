//! Fit a limited dictionary of wind-shaped grasses to each physical page.
//! No generator code is linked into either the authority or the game.
use lab_paint::bower;
mod land;
mod littoral;
mod stamps;
mod yards;
use crate::atlas::*;
use lab_paint::Dice;
use land::{Canopy, Soil};
use wire::{
    P, harbor, inlet, p,
    region::{self, CELLS, STEP, Tile},
    stream,
};
use yards::Yards;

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

fn dry(yards: &Yards, q: P) -> bool {
    let seed = yards.seed;
    let site = wire::haven::site(seed);
    let clear = if yards.near(q, 0.001) {
        yards.soil(q).is_some()
    } else {
        !region::detailed(seed, q.x, q.z)
            && sea_depth(seed, q) == 0.
            && inlet::water(seed, q).is_none()
    };
    clear
        && !(wire::valley::works(seed, q) && swept(seed, q))
        && !site.field(q)
        && q.dist(harbor::beacon(seed)) > 2.4
        && (site.wet(q) == 0. || region::height(seed, q.x, q.z) >= site.water_y + 0.12)
}

// Horizontal reach of the living blades, including the maximum excursion
// in wind.wgsl. A stem outside a doorway can still sweep through its jamb.
fn reach(tuft: &Tuft) -> f32 {
    tuft.blades
        .iter()
        .enumerate()
        .map(|(i, b)| {
            let h = tuft.length * b.scale;
            let bend = tuft.lean + b.radial * if i == 2 { 1.3 } else { 0.48 };
            let tip = b.radial * b.distance + bend * h;
            tip.len() + 0.271 * (h * 1.47).min(1.)
        })
        .fold(0.24, f32::max)
}

// Each elementary cell has two constant slopes. Use exactly the same
// diagonal and root coordinates as the renderer and authority.
fn slope([a, b, c, d]: [f32; 4]) -> [f32; 2] {
    [b, c].map(|y| ((a - y).powi(2) + (d - y).powi(2)) / (STEP * STEP))
}

// The survival trial is independent for every root. A change to one
// neighbourhood must not reshuffle the draws of adjacent plants.
fn pasture(soil: Soil, gravel: bool) -> f32 {
    if gravel {
        0.53
    } else {
        (1. - soil.scour * 0.78) * (1. - soil.shade * 0.79)
    }
}

fn retains(draw: f32, threshold: f32, rise: f32) -> bool {
    draw < threshold * (1. - ((rise - 0.25) / 0.75).clamp(0., 1.))
}

struct Cell {
    base: P,
    heights: [f32; 4],
    near_water: bool,
}

fn choose(
    yards: &Yards,
    cell: Cell,
    soil: Soil,
    stamps: &[Stamp],
    entropy: u64,
    blooms: &mut usize,
) -> u16 {
    let Cell {
        base,
        heights,
        near_water,
    } = cell;
    let seed = yards.seed;
    let center = base + p(0.5 * STEP, 0.5 * STEP);
    // Ground ownership and plant eligibility differ in the port. Read the
    // final relief of its small terraces, not the underlying catchment.
    let town = yards.near(center, 0.);
    let heights = if town {
        [
            base,
            base + p(STEP, 0.),
            base + p(0., STEP),
            base + p(STEP, STEP),
        ]
        .map(|q| wire::terrain::town::height(seed, q))
    } else {
        heights
    };
    if (!town && region::detailed(seed, center.x, center.z))
        || (heights.iter().all(|y| *y < TIDE) && sea_depth(seed, center) > 0.)
    {
        return OMIT;
    }
    let ancient = wire::valley::works(seed, center);
    if town && ancient {
        return OMIT;
    }
    if ancient && (swept(seed, center) || soil.path + soil.shade * 0.44 + soil.wet * 0.23 < 1.64) {
        return PAVING;
    }
    let grade = slope(heights);
    if grade.iter().any(|&g| g > 1.) {
        return if town { OMIT } else { BEDROCK };
    }
    let mut dice = Dice(entropy);
    let key =
        soil.habitat(center) as usize * stamps::VARIANTS + entropy as usize % stamps::VARIANTS;
    let island = wire::haven::site(seed);
    // Inspect roots as well as stem centres in the footprint of the
    // terraces and around the detailed sites and water. A leaf can reach
    // into the next physical cell even where the stem is clear.
    let bank = center - island.pond;
    let border = near_water
        || yards.near(center, STEP)
        || center.dist(harbor::beacon(seed)) < 2.4 + STEP
        || bank.x.abs().max(bank.z.abs()) < wire::haven::BANK_SIDE as f32 + 2.
        || center.dist(island.farm) < wire::haven::FIELD_HALF.len() + 2.
        || (center.x.abs() < wire::valley::grid::EAST + 2.
            && (wire::valley::grid::SOUTH - 2. ..wire::valley::grid::NORTH + 2.)
                .contains(&center.z));
    let mut bits = (key as u16) << TUFTS;
    for (k, tuft) in stamps[key].iter().enumerate() {
        let draw = dice.r();
        let q = base + tuft.origin;
        let rise = grade[usize::from(tuft.origin.x <= tuft.origin.z)];
        let gravel = matches!(tuft.detail, Detail::Gravel);
        if yards.near(q, STEP) && !yards.room(q, if gravel { 0.18 } else { reach(tuft) }) {
            continue;
        }
        let threshold = if yards.near(q, 0.001) {
            // Traffic and flood lay the bare patches. Leave the public paving
            // to the estuary mesh, even in the centres of trafficked lanes.
            if gravel {
                continue;
            }
            let habitat = inlet::soil(seed, q);
            (0.14 + 0.6 * habitat.cover + 0.36 * habitat.fertility)
                * (1. - habitat.flood * 0.72)
                * (1. - soil.shade * 0.67)
        } else if ancient {
            // In the works fine soil collects against cold stone. Let
            // broad-leaved ground cover take over from the drier grasses.
            let cover = (soil.path - 1.18) * 0.38 + soil.shade * 0.47 + soil.wet * 0.23;
            if gravel { 0.32 } else { cover.clamp(0., 0.76) }
        } else {
            pasture(soil, gravel)
        };
        // Larger grades shed soil. The seed of one clump is independent
        // of the success of its neighbours.
        if !retains(draw, threshold, rise)
            || (soil.path < 2.6 && (land::verge(seed, q) < 0.74 + draw * 0.88) != gravel)
            || (border && !dry(yards, q))
        {
            continue;
        }
        if !gravel
            && border
            && tuft
                .blades
                .iter()
                .flat_map(|b| b.feet(q))
                .any(|q| !dry(yards, q))
        {
            continue;
        }
        if let Detail::Blossom(_) = tuft.detail {
            if *blooms == 96
                || (border
                    && [p(0.009, 0.), p(0., 0.009)]
                        .into_iter()
                        .any(|v| !dry(yards, q + v) || !dry(yards, q - v)))
            {
                continue;
            }
            *blooms += 1;
        }
        bits |= 1 << k;
    }
    if bits & ROOTS != 0 {
        bits
    } else if town {
        OMIT
    } else {
        0
    }
}

// Preserve the exact uncompressed authoring samples until a tile has
// passed all coverage tests. Vertex handles are private to each world.
const RAW_VERTICES: usize = VERTICES * 2;
const RAW_BLOCK: usize = BLOCK + VERTICES;
fn block(seed: u64, tile: Tile, cover: &Canopy, stamps: &[Stamp]) -> Option<[u8; RAW_BLOCK]> {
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
    let mut bytes = [0; RAW_BLOCK];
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
    // An inlet now spans the entire map. An interpolated river surface
    // cannot exist without stage samples, nor sea over dry triangles.
    // Read each vertex once, with one extra cell across tile boundaries.
    // A root can extend at most 0.20 m into a neighbour (atlas::valid).
    const { assert!(STEP == inlet::STEP && STEP > 0.20) };
    let water: [[bool; CELLS + 3]; CELLS + 3] = std::array::from_fn(|j| {
        std::array::from_fn(|i| {
            let at = point(i, j) - p(STEP, STEP);
            let y = if (1..=CELLS + 1).contains(&i) && (1..=CELLS + 1).contains(&j) {
                heights[j - 1][i - 1]
            } else {
                region::sample(seed, at.x, at.z)
            };
            y < harbor::SEA + 0.5 || inlet::stage(seed, at).is_some()
        })
    });
    let mut blooms = 0;
    // A coprime traversal spreads the 96-flower budget across the tile.
    for slot in 0..CELLS * CELLS {
        let k = slot * 173 % (CELLS * CELLS);
        let (i, j) = (k % CELLS, k / CELLS);
        let corners = [(j, i), (j, i + 1), (j + 1, i), (j + 1, i + 1)];
        let heights = corners.map(|(z, x)| heights[z][x]);
        let soil = Soil::center(corners.map(|(z, x)| soil[z][x]));
        let bits = choose(
            &cover.yards,
            Cell {
                base: point(i, j),
                heights,
                near_water: water[j..j + 4]
                    .iter()
                    .any(|line| line[i..i + 4].contains(&true)),
            },
            soil,
            stamps,
            stream(key, k as u64),
            &mut blooms,
        );
        let dest = RAW_VERTICES + k * 2;
        bytes[dest..dest + 2].copy_from_slice(&bits.to_le_bytes());
    }
    Some(bytes)
}

/// Record colours on first use in survey order. No hash iteration order
/// enters the release. The last byte is the unmodified shade/wear pair.
#[derive(Default)]
struct Palette {
    keys: std::collections::BTreeMap<[u8; 4], u16>,
    colors: Vec<u8>,
}

impl Palette {
    fn tile(&mut self, raw: &[u8; RAW_BLOCK], tiles: &mut Vec<u8>) {
        let start = tiles.len();
        for &rgba in raw[..RAW_VERTICES].as_chunks::<4>().0 {
            let handle = self.keys.entry(rgba).or_insert_with(|| {
                let next = u16::try_from(self.colors.len() / 4).expect(
                    "meadow page exceeds 65,536 distinct pigment and exposure combinations",
                );
                self.colors.extend(rgba);
                next
            });
            tiles.extend(handle.to_le_bytes());
        }
        tiles.extend_from_slice(&raw[RAW_VERTICES..]);
        assert_eq!(tiles.len() - start, BLOCK);
    }
}

pub fn build() {
    let mut args = std::env::args().skip(1);
    let out = args.next().expect("output path");
    let source = args.next().expect("stamp seed").parse().expect("u64 seed");
    std::fs::write(out, bake(source)).unwrap();
}

/// The recipe seed shapes the shared stamps. Each island fits its own turf.
pub fn bake(source: u64) -> Vec<u8> {
    let stamps = stamps::forms(source);
    let mut bytes = MAGIC.to_vec();
    bytes.extend(grid());
    bytes.extend([0; 4]);
    for stamp in &stamps {
        bincode::serialize_into(&mut bytes, stamp).unwrap();
    }
    let start = bytes.len();
    bytes[12..16].copy_from_slice(&((start - 16) as u32).to_le_bytes());
    let ids = wire::worlds::installed();
    let directory = ids.len() * DIRECTORY_PAGE;
    let palettes = start + directory + ids.len() * WORLD_RECORD;
    bytes.resize(palettes, 0);
    let mut tiles = Vec::new();
    let mut pages = Vec::new();
    let mut count = 0u16;
    for (world, &seed) in ids.iter().enumerate() {
        let mut palette = Palette::default();
        let cover = Canopy::page(seed);
        let mut live = 0;
        let mut town_roots = 0;
        let first = count;
        for z in NORTHING {
            for x in EASTING {
                let tile = (x, z);
                let Some(payload) = block(seed, tile, &cover, &stamps) else {
                    continue;
                };
                let at = start + index(seed, tile).unwrap();
                count = count
                    .checked_add(1)
                    .expect("meadow directory cannot address another tile");
                bytes[at..at + 2].copy_from_slice(&count.to_le_bytes());
                let corner = region::corner(tile);
                let half = 0.5 * region::SIZE;
                let port = cover.yards.near(corner + p(half, half), half);
                for (i, raw) in payload[RAW_VERTICES..]
                    .as_chunks::<2>()
                    .0
                    .iter()
                    .enumerate()
                {
                    let count = (u16::from_le_bytes(*raw) & ROOTS).count_ones();
                    live += count;
                    if port && count > 0 {
                        let center =
                            corner + p((i % CELLS) as f32 + 0.5, (i / CELLS) as f32 + 0.5) * STEP;
                        if cover.yards.near(center, 0.) {
                            town_roots += count;
                        }
                    }
                }
                palette.tile(&payload, &mut tiles);
                let projected = bytes.len() + palette.colors.len() + tiles.len() + 32;
                assert!(
                    projected <= LIMIT,
                    "meadow.pack would exceed {LIMIT} bytes at {seed}, tile {tile:?} ({projected} bytes). Review block storage and coastline extent."
                );
            }
        }
        let record = start + directory + world * WORLD_RECORD;
        bytes[record..record + 8].copy_from_slice(&seed.to_le_bytes());
        let colors = (palette.colors.len() / 4) as u32;
        bytes[record + 8..record + 12].copy_from_slice(&colors.to_le_bytes());
        bytes.extend_from_slice(&palette.colors);
        assert!(live > 0, "page {seed} has no plants or gravel");
        assert!(town_roots > 0, "page {seed} has no meadow inside the port");
        println!("page {seed} dry port tufts {town_roots}");
        pages.push((live, seed, count - first));
    }
    let colors = bytes.len() - palettes;
    bytes.extend_from_slice(&tiles);
    // Exercise the shipping reader before admitting any generated page.
    let body = &bytes[start..];
    let decoded = Tiles::read(body).expect("invalid meadow catalog");
    for &seed in wire::worlds::installed() {
        for z in NORTHING {
            for x in EASTING {
                if let Some((tile, palette)) = decoded.block(body, seed, (x, z)) {
                    assert!(
                        tile[..VERTICES].chunks_exact(2).all(|p| {
                            (u16::from_le_bytes([p[0], p[1]]) as usize) < palette.len() / 4
                        }),
                        "unbound pigment on {seed} at {x},{z}"
                    );
                }
            }
        }
    }
    let prior = 48 + (start - 16) + directory + count as usize * RAW_BLOCK;
    println!(
        "{} unique colour/exposure entries, {prior} bytes before indexing",
        colors / 4
    );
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
    bytes
}

#[cfg(test)]
mod tests;
