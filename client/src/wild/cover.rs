//! Address a compiled stand without allocating per tile. The only reconstructed
//! geometry is the active distance band, projected onto the physics grid.
use super::{CELLS, STEP, Tile, atlas::*, colour, region};
use crate::landscape::soil::{Ground, mix, shelter};
use std::{borrow::Cow, sync::OnceLock};
use wire::{P, p};

static BUNDLED: &[u8] = include_bytes!("../../../content/current/meadow.pack");

struct Meadow {
    bytes: Cow<'static, [u8]>,
    offset: usize,
    tiles: Tiles,
    forms: Vec<Stamp>,
}

impl Meadow {
    fn decode(bytes: Cow<'static, [u8]>) -> Result<Self, &'static str> {
        let Some((header, body)) = bytes.split_at_checked(8) else {
            return Err("truncated header");
        };
        if header[..4] != grid() {
            return Err("different meadow survey dimensions");
        }
        let n = u32::from_le_bytes(header[4..8].try_into().unwrap()) as usize;
        let Some((mut cursor, rest)) = body.split_at_checked(n) else {
            return Err("truncated stamp library");
        };
        let mut forms = Vec::with_capacity(FORMS);
        for _ in 0..FORMS {
            let stamp =
                bincode::deserialize_from(&mut cursor).map_err(|_| "invalid stamp format")?;
            if !valid(&stamp) {
                return Err("invalid stem geometry");
            }
            forms.push(stamp);
        }
        if !cursor.is_empty() {
            return Err("trailing stamp data");
        }
        let offset = 8 + n;
        let tiles = Tiles::read(rest)?;
        Ok(Self {
            bytes,
            offset,
            tiles,
            forms,
        })
    }

    fn block(&self, seed: u64, key: Tile) -> Option<(&[u8], &[u8])> {
        self.tiles.block(&self.bytes[self.offset..], seed, key)
    }
}

pub(super) struct Surface {
    pub pigment: u32,
    pub wear: f32,
    pub shade: f32,
}

#[derive(Clone, Copy, PartialEq)]
pub(super) enum Bed {
    Grass,
    Rock,
    Paving,
}

pub(super) struct CoverTile {
    seed: u64,
    stamps: &'static [Stamp],
    data: &'static [u8],
    palette: &'static [u8],
    pub(super) corner: wire::P,
    pub(super) town: wire::terrain::format::Grid,
}

pub(super) fn lookup(seed: u64, key: Tile) -> Option<CoverTile> {
    static STORE: OnceLock<Meadow> = OnceLock::new();
    let meadow = STORE.get_or_init(|| {
        let data = wire::content::read("meadow", BUNDLED, MAGIC, LIMIT).expect("meadow release");
        Meadow::decode(data).unwrap_or_else(|e| {
            panic!("{e}. Verify meadow.pack with python3 tools/content.py check meadow")
        })
    });
    let (data, palette) = meadow.block(seed, key)?;
    Some(CoverTile {
        seed,
        stamps: &meadow.forms,
        data,
        palette,
        corner: region::corner(key),
        town: wire::terrain::format::Grid(wire::inlet::site(seed).origin),
    })
}

impl CoverTile {
    fn survey(&self, x: usize, z: usize) -> Surface {
        let p = vertex(self.data, self.palette, x, z);
        Surface {
            pigment: u32::from_be_bytes([0, p[0], p[1], p[2]]),
            shade: (p[3] >> 4) as f32 / 15.,
            wear: (p[3] & 15) as f32 / 15.,
        }
    }
    pub fn vertex(&self, x: usize, z: usize) -> Surface {
        let mut surface = self.survey(x, z);
        let q = self.corner + p(x as f32, z as f32) * STEP;
        // Preserve the estuary seam, tilled ground and the compiler's tidal
        // slate palette. The 2.1 m limit is shared with meadow/land.rs.
        if self.town.contains(q) || wire::haven::site(self.seed).field(q) {
            return surface;
        }
        let high = region::sample(self.seed, q.x, q.z) - (wire::harbor::SEA + 2.1);
        if high > 0. {
            let ground = Ground::at(self.seed, q, surface.shade, surface.wear);
            let dye = ground.pigment(surface.pigment);
            surface.pigment = mix(surface.pigment, dye, high / STEP);
            surface.shade = ground.shade;
            surface.wear = ground.wear;
        }
        surface
    }

    /// Interpolate the two packed observations on the same diagonal as
    /// region::height. Root offsets are in metres inside this 2 m cell.
    pub fn underfoot(&self, x: usize, z: usize, offset: P) -> Ground {
        let u = offset.x / STEP;
        let v = offset.z / STEP;
        let a = self.survey(x, z);
        let b = if u > v {
            self.survey(x + 1, z)
        } else {
            self.survey(x, z + 1)
        };
        let c = self.survey(x + 1, z + 1);
        let at = |a: f32, b: f32, c: f32| a * (1. - u.max(v)) + b * (u - v).abs() + c * u.min(v);
        let q = self.corner + p(x as f32, z as f32) * STEP + offset;
        let mut shade = at(a.shade, b.shade, c.shade);
        let wear = if self.town.contains(q) {
            // A narrow garden gate is finer than the meadow grid.
            shade = shade.max(shelter(q, wire::terrain::town::plots(self.seed)));
            wire::terrain::town::wear(self.seed, q).max(wire::tracks::wear(self.seed, q))
        } else {
            at(a.wear, b.wear, c.wear)
        };
        Ground::at(self.seed, q, shade, wear)
    }
    fn code(&self, x: usize, z: usize) -> u16 {
        let k = VERTICES + 2 * (CELLS * z + x);
        u16::from_le_bytes([self.data[k], self.data[k + 1]])
    }
    pub fn bed(&self, x: usize, z: usize) -> Option<Bed> {
        // A town cell may have living roots. Its triangles still belong to
        // the half-metre estuary surface. The two grids share their edges.
        let center = self.corner + wire::p(x as f32 + 0.5, z as f32 + 0.5) * STEP;
        if self.town.contains(center) {
            return None;
        }
        match self.code(x, z) {
            OMIT => None,
            PAVING => Some(Bed::Paving),
            BEDROCK => Some(Bed::Rock),
            _ => Some(Bed::Grass),
        }
    }
    pub fn square(&self, x: usize, z: usize) -> (&Stamp, u16) {
        let code = self.code(x, z);
        (&self.stamps[code as usize >> TUFTS], code & ROOTS)
    }
}

/// Detailed surveys blend against the exact colour on either side of the join.
pub(super) fn pigment(seed: u64, x: f32, z: f32) -> u32 {
    let key = region::key(wire::p(x, z));
    let tile = lookup(seed, key).expect("detail boundary inside meadow survey");
    let q = region::corner(key);
    let (u, w) = ((x - q.x) / STEP, (z - q.z) / STEP);
    let i = (u as usize).min(CELLS - 1);
    let j = (w as usize).min(CELLS - 1);
    let row = |k| {
        colour(
            tile.vertex(i, k).pigment,
            tile.vertex(i + 1, k).pigment,
            u - i as f32,
        )
    };
    colour(row(j), row(j + 1), w - j as f32)
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn reject_wrong_geometry_and_truncated_blocks() {
        let data = wire::content::read("meadow", BUNDLED, MAGIC, LIMIT).unwrap();
        let meadow = Meadow::decode(data).unwrap();
        let mut header = meadow.bytes[..8].to_vec();
        assert!(Meadow::decode(Cow::Owned(header.clone())).is_err());
        header[2] ^= 1;
        assert_eq!(
            Meadow::decode(Cow::Owned(header)).err(),
            Some("different meadow survey dimensions")
        );
        let mut corrupt = meadow.bytes[..meadow.offset].to_vec();
        corrupt[8..12].copy_from_slice(&f32::NAN.to_le_bytes());
        assert_eq!(
            Meadow::decode(Cow::Owned(corrupt)).err(),
            Some("invalid stem geometry")
        );
        let mut truncated = meadow.bytes.into_owned();
        truncated.pop();
        assert_eq!(
            Meadow::decode(Cow::Owned(truncated)).err(),
            Some("wrong meadow extent")
        );
    }

    #[test]
    fn the_fine_port_keeps_its_pigment_and_its_own_traffic_under_the_grass() {
        use wire::{inlet, terrain::town, tracks};
        for &seed in wire::worlds::installed() {
            let q = town::well_side(seed);
            let tile = lookup(seed, region::key(q)).unwrap();
            let local = q - tile.corner;
            let i = (local.x / STEP) as usize;
            let j = (local.z / STEP) as usize;
            let offset = local - p(i as f32, j as f32) * STEP;
            let ground = tile.underfoot(i, j, offset);
            assert_eq!(ground.soil, inlet::soil(seed, q));
            assert_eq!(ground.wear, town::wear(seed, q).max(tracks::wear(seed, q)));
            assert_eq!(tile.vertex(i, j).pigment, tile.survey(i, j).pigment);
            assert!(tile.bed(i, j).is_none());
        }
    }

    #[test]
    #[ignore = "extended survey of all visible cells and compiled root positions"]
    fn every_page_retains_dry_ground_and_keeps_plants_clear_of_water_and_mechanisms() {
        use wire::{P, haven, p, valley};
        let mut cells = 0;
        let mut roots = 0;
        let mut paving = 0;
        for &seed in wire::worlds::installed() {
            let mut port_roots = 0;
            let site = haven::site(seed);
            let mut streets = wire::port::buildings(seed);
            streets.extend([wire::harbor::pier(seed), wire::terrain::town::bridge(seed)]);
            let check = |q: P| {
                // Growth in an abandoned court is intentional. Wet
                // ground and the moving works must still stay clear.
                assert!(
                    wire::inlet::water(seed, q).is_none(),
                    "river over root at {seed} {q:?}"
                );
                assert!(q.dist(wire::harbor::beacon(seed)) > 2.4);
                if valley::works(seed, q) {
                    let lock = valley::lock::site(seed);
                    let delta = q - lock.plate;
                    assert!(
                        delta.x.abs() >= valley::lock::PAN + 1.
                            || !(-valley::lock::RUN - 2.0..=valley::lock::PAN + 1.)
                                .contains(&delta.z),
                        "root in counterweight run at {seed} {q:?}"
                    );
                    for shutter in [lock.gate, lock.shortcut, valley::gates(seed)[0]] {
                        let (along, side) = shutter.offset(q);
                        assert!(
                            along.abs() >= 3.5 || side >= shutter.half_width + 0.8,
                            "root across opening at {seed} {q:?}"
                        );
                    }
                    assert!(
                        valley::wicket::sites(seed)
                            .iter()
                            .all(|w| q.dist(w.center) >= 3.1)
                    );
                }
                if wire::terrain::town::inside(seed, q) {
                    use wire::terrain::town;
                    assert!(
                        !streets.iter().any(|b| b.contains(q, 0.)),
                        "plant in structure at {seed} {q:?}"
                    );
                    assert!(
                        town::wear(seed, q).max(wire::tracks::wear(seed, q)) < 0.22,
                        "traffic over root at {seed} {q:?}"
                    );
                    if let Some(history) = town::history(seed) {
                        for field in &history.holdings {
                            let r = field.center - q;
                            assert!(
                                !field.tended(&history.households)
                                    || r.x.abs() >= field.half.x
                                    || r.z.abs() >= field.half.z,
                                "wild root in the crop at {seed} {q:?}"
                            );
                        }
                    }
                } else {
                    assert!(
                        !region::detailed(seed, q.x, q.z),
                        "root in waterworks survey at {seed} {q:?}"
                    );
                }
                assert!(!site.field(q), "plant in farm at {seed} {q:?}");
                assert_eq!(region::sea_depth(seed, q), 0., "wet root at {seed} {q:?}");
                if site.wet(q) > 0. {
                    assert!(
                        region::height(seed, q.x, q.z) >= site.water_y + 0.12,
                        "root under pond at {seed} {q:?}"
                    );
                }
            };
            for z in NORTHING {
                for x in EASTING {
                    let key = (x, z);
                    let q = region::corner(key);
                    let tile = lookup(seed, key);
                    let rows = super::super::heights(seed, key);
                    for j in 0..CELLS {
                        for i in 0..CELLS {
                            let base = q + p(i as f32 * STEP, j as f32 * STEP);
                            let center = base + p(STEP * 0.5, STEP * 0.5);
                            let above = [
                                rows[j][i],
                                rows[j][i + 1],
                                rows[j + 1][i],
                                rows[j + 1][i + 1],
                            ]
                            .into_iter()
                            .any(|h| h >= TIDE);
                            let bed = tile.as_ref().and_then(|t| t.bed(i, j));
                            assert_eq!(
                                bed.is_some(),
                                (above || region::sea_depth(seed, center) <= 0.)
                                    && !region::detailed(seed, center.x, center.z),
                                "surface coverage at {seed} {center:?}"
                            );
                            let Some(tile) = tile.as_ref() else {
                                continue;
                            };
                            cells += usize::from(bed.is_some());
                            let inside = valley::works(seed, center);
                            if bed == Some(Bed::Paving) {
                                assert!(inside, "paving beyond the works at {seed} {center:?}");
                                paving += 1;
                            }
                            let (form, mask) = tile.square(i, j);
                            for (k, tuft) in form.iter().enumerate() {
                                if mask & (1 << k) == 0 {
                                    continue;
                                }
                                let stem = base + tuft.origin;
                                check(stem);
                                if !matches!(tuft.detail, Detail::Gravel) {
                                    if tile.town.contains(stem) {
                                        assert!(bed.is_none(), "coarse ground under a town root");
                                        port_roots += 1;
                                    }
                                    roots += 1;
                                    for foot in tuft.blades.iter().flat_map(|b| b.feet(stem)) {
                                        check(foot);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            assert!(port_roots > 0, "no meadow inside the port on {seed}");
        }
        assert!(roots > 0 && paving > 0);
        println!("{cells} visible cells, {paving} paved, {roots} living tufts");
    }
}
