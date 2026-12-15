use serde::{Deserialize, Serialize};
pub mod flock;
pub mod village;
use std::collections::BTreeMap;
use wire::*;
pub const PACKS: &[(&str, &str)] = include!(concat!(env!("OUT_DIR"), "/packs.rs"));
#[derive(Deserialize, Debug)]
pub struct Pack {
    pub id: String,
    #[serde(default)]
    pub requires: Vec<String>,
    #[serde(default)]
    pub variant: bool,
    #[serde(flatten)]
    pub kind: Kind,
}
#[derive(Deserialize, Debug)]
#[serde(rename_all = "lowercase")]
pub enum Kind {
    District {
        width_m: f32,
        bend_m: f32,
    },
    Art {
        family: String,
        radius_m: f32,
        pivot: String,
        triangles: u32,
        clip: String,
    },
    Inhabitant(Grazer),
    Gadget(Food),
    Puzzle(Scale),
}
#[derive(Serialize, Deserialize, Debug, Clone, Copy, Default)]
#[serde(deny_unknown_fields)]
pub struct Grazer {
    pub mass_kg: f32,
    pub follows_fruit_m: f32,
    pub speed_mps: f32,
    pub flees_db: u8,
}
#[derive(Serialize, Deserialize, Debug, Clone, Copy, Default)]
#[serde(deny_unknown_fields)]
pub struct Food {
    pub scent_m: f32,
    pub drop_m: f32,
}
#[derive(Serialize, Deserialize, Debug, Clone, Copy)]
#[serde(deny_unknown_fields)]
pub struct Scale {
    pub weight_kg: f32,
    /// Supported mass at which the lever balances the counterweighted gate.
    pub threshold_kg: f32,
    pub half_m: f32,
    /// Nominal speed rating for the brake. The load determines actual travel time.
    pub travel_ticks: u16,
}
impl Default for Scale {
    fn default() -> Self {
        Self {
            weight_kg: 55.,
            threshold_kg: 32.,
            half_m: 1.15,
            travel_ticks: 48,
        }
    }
}
#[derive(Serialize, Deserialize, Debug, Clone, Copy)]
pub struct Rules {
    pub grazer: Grazer,
    pub food: Food,
    pub scale: Scale,
    pub width: f32,
    pub bend: f32,
    pub pot: f32,
}
impl Rules {
    pub fn load() -> Self {
        Self::read(PACKS).unwrap_or_else(|e| panic!("{e}"))
    }
    pub fn read(rows: &[(&str, &str)]) -> std::result::Result<Self, String> {
        Self::select(rows, None)
    }
    /// Optional variants opt into one capability without changing any other stream.
    /// The reference edition uses the base definitions unless a caller requests a variant.
    pub fn select(
        rows: &[(&str, &str)],
        variant: Option<&str>,
    ) -> std::result::Result<Self, String> {
        let mut defs = BTreeMap::new();
        for &(path, text) in rows {
            let value: serde_json::Value =
                serde_json::from_str(text).map_err(|e| format!("{path}: {e}"))?;
            let obj = value
                .as_object()
                .ok_or_else(|| format!("{path}: expected a pack object"))?;
            let mut capabilities = obj
                .keys()
                .filter(|k| !matches!(k.as_str(), "id" | "variant" | "requires"));
            if capabilities.next().is_none() || capabilities.next().is_some() {
                return Err(format!("{path}: expected exactly one capability"));
            }
            let pack: Pack = serde_json::from_str(text).map_err(|e| format!("{path}: {e}"))?;
            if !pack.id.contains('.')
                || pack.id.split('.').any(str::is_empty)
                || !pack
                    .id
                    .bytes()
                    .all(|b| b.is_ascii_lowercase() || b == b'.' || b == b'_')
            {
                return Err(format!("{path}: expected namespace.name"));
            }
            if let Some((origin, _)) = defs.insert(pack.id.clone(), (path, pack)) {
                return Err(format!("{path}: duplicate id from {origin}"));
            }
        }
        let mut r = Self {
            grazer: Grazer::default(),
            food: Food::default(),
            scale: Scale::default(),
            width: 8.,
            bend: 5.,
            pot: 0.3,
        };
        if let Some(id) = variant
            && !defs.get(id).is_some_and(|(_, p)| p.variant)
        {
            return Err(format!("unknown variant {id}"));
        }
        let mut sources = BTreeMap::new();
        for (path, pack) in defs
            .values()
            .filter(|(_, p)| !p.variant)
            .chain(defs.values().filter(|(_, p)| p.variant))
        {
            let key = match pack.kind {
                Kind::District { .. } => "district",
                Kind::Art { .. } => "art",
                Kind::Inhabitant(_) => "inhabitant",
                Kind::Gadget(_) => "gadget",
                Kind::Puzzle(_) => "puzzle",
            };
            if !pack.variant
                && let Some(prev) = sources.insert(key, path)
            {
                return Err(format!(
                    "{path}: {key} already defined by {prev}, mark a selectable alternative with variant=true"
                ));
            }
            let original = r;
            for dep in &pack.requires {
                if !defs.contains_key(dep) {
                    return Err(format!("{path}: missing {dep}"));
                }
            }
            match &pack.kind {
                Kind::District { width_m, bend_m }
                    if (7.5..=10.).contains(width_m) && (4.0..=6.).contains(bend_m) =>
                {
                    r.width = *width_m;
                    r.bend = *bend_m
                }
                Kind::Art {
                    family,
                    radius_m,
                    pivot,
                    triangles,
                    clip,
                } if family == "terracotta"
                    && pivot == "base"
                    && clip == "still"
                    && (12..=600).contains(triangles)
                    && (0.1..=0.5).contains(radius_m) =>
                {
                    r.pot = *radius_m
                }
                Kind::Inhabitant(g)
                    if (10.0..=100.).contains(&g.mass_kg)
                        && (2.0..=20.).contains(&g.follows_fruit_m)
                        && (0.5..=3.).contains(&g.speed_mps)
                        && (10..=100).contains(&g.flees_db) =>
                {
                    r.grazer = *g
                }
                Kind::Gadget(f)
                    if (1.0..=20.).contains(&f.scent_m) && (0.6..=1.7).contains(&f.drop_m) =>
                {
                    r.food = *f
                }
                Kind::Puzzle(s)
                    if (12.0..=65.).contains(&s.threshold_kg)
                        && (s.threshold_kg + 1.0..=100.).contains(&s.weight_kg)
                        && (1.0..=1.4).contains(&s.half_m)
                        && (30..=90).contains(&s.travel_ticks) =>
                {
                    r.scale = *s
                }
                _ => {
                    return Err(format!(
                        "{path}: invalid units, bounds, material, pivot, clip or budget for {:?}",
                        pack.kind
                    ));
                }
            }
            if pack.variant && Some(pack.id.as_str()) != variant {
                r = original;
            }
        }
        Ok(r)
    }
}
pub fn layout(seed: u64, r: Rules) -> Layout {
    let a = stream(seed, 47);
    let sign = if a & 1 == 0 { 1. } else { -1. };
    let s = if a & 2 == 0 { 1. } else { -1. };
    let bend = sign * (r.bend + ((a >> 2) % 3) as f32 * 0.45);
    let w = r.width + ((a >> 5) % 4) as f32 * 0.45;
    let mut blocks = vec![];
    let mut rect = |x0: f32, x1: f32, z0: f32, z1: f32, top: f32| {
        blocks.push(Block {
            center: p((x0 + x1) * 0.5, (z0 + z1) * 0.5),
            half: p((x1 - x0) * 0.5, (z1 - z0) * 0.5),
            top,
        })
    };
    for (z0, z1, l, h, top) in [
        (8., 12.4, -1.97, 1.97, 10.4),
        (12.4, 16.6, bend.min(0.) - 2., bend.max(0.) + 2., 11.6),
        (16.6, 19.4, bend - 2., bend + 2., 13.2),
        (19.4, 23.6, bend.min(0.) - 2., bend.max(0.) + 2., 10.7),
        (23.6, 26., -2.25, 2.25, 7.8),
        (26., 39.6, -w, w, 4.0),
        (39.6, 40.4, -1.8, 1.8, 10.2),
        (40.4, 54., -w, w, 4.1),
    ] {
        rect(-14., l, z0, z1, top);
        rect(h, 14., z0, z1, top + if top > 6. { 0.7 } else { 0. });
    }
    // The end of this district is a closed cistern, approached through the sluice.
    rect(-14., 14., 54., 56., 8.2);
    // Horizontal footprints of the visible masses in the outer wall.
    // The flanks, alleys between slabs and the rear face remain accessible.
    for dir in [-1., 1.] {
        for (x, end, z, back) in [
            (14., 103., 7.86, 17.86),
            (14., 18., 28., 43.),
            (18., 37., 22., 37.),
            (37., 64., 26., 41.),
            (64., 126., 21., 36.),
            (14., 29., 52., 67.),
            (29., 63., 48., 63.),
            (63., 81., 53., 68.),
            (81., 150., 42., 57.),
        ] {
            let (l, r) = if dir < 0. { (-end, -x) } else { (x, end) };
            rect(l, r, z, back, 42.);
        }
    }
    rect(-1.44, -1.29, -40.82 - COUNTRY, -38.34 - COUNTRY, 1.);
    rect(1.29, 1.44, -40.82 - COUNTRY, -38.34 - COUNTRY, 1.);
    let lamp = harbor::BEACON;
    rect(
        lamp.x - 1.85,
        lamp.x + 1.85,
        lamp.z - 1.85,
        lamp.z + 1.85,
        harbor::LIGHT,
    );
    blocks.extend(terrain::homes());
    blocks.push(MILL_RACE);
    blocks.push(Block {
        center: terrain::WELL,
        half: p(0.94, 0.94),
        top: terrain::town_height(terrain::WELL.x, -54.) + 3.17,
    });
    blocks.push(Block {
        center: terrain::MARKET,
        half: p(1.2, 1.5),
        top: terrain::town_height(terrain::MARKET.x, -54.) + 2.77,
    });
    let z = 34.5 + ((a >> 9) % 3) as f32 * 0.55;
    Layout {
        seed,
        bend,
        side: s,
        width: w,
        blocks,
        plate: p(s * 2.65, z),
        barrel: p(s * 2.65, z - 4.2),
        food: p(-s * 1.75, 29.),
        pen: p(s * (w - 1.9), z + 1.),
        den: p(-s * (w - 1.), 37.),
        refuge: START,
        latch: p(1.42, 41.1),
        prize: p(0., 47.),
        half_plate: r.scale.half_m,
    }
}
/// Resolve competing stimuli without any knowledge of a mechanism.
pub fn forage(g: Grazer, pos: P, home: P, fruit: Option<(P, f32)>, noise: u8, evening: bool) -> P {
    if evening || noise >= g.flees_db {
        return home;
    }
    fruit
        .filter(|(q, r)| pos.dist(*q) <= r.min(g.follows_fruit_m))
        .map_or(home, |(q, _)| q)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn packs() {
        Rules::load();
    }
    #[test]
    fn adding_an_alternative_cannot_silently_replace_the_live_pack() {
        let original = (
            "base",
            r#"{"id":"one.fruit","gadget":{"scent_m":4,"drop_m":1}}"#,
        );
        let alt = (
            "alt",
            r#"{"id":"two.fruit","variant":true,"gadget":{"scent_m":9,"drop_m":1}}"#,
        );
        for entries in [[original, alt], [alt, original]] {
            assert_eq!(Rules::read(&entries).unwrap().food.scent_m, 4.);
            assert_eq!(
                Rules::select(&entries, Some("two.fruit"))
                    .unwrap()
                    .food
                    .scent_m,
                9.
            );
        }
        let duplicate = (
            "other",
            r#"{"id":"two.fruit","gadget":{"scent_m":6,"drop_m":1}}"#,
        );
        let e = Rules::read(&[duplicate, original]).unwrap_err();
        assert!(e.contains("other") && e.contains("base"));
        assert!(
            Rules::read(&[original, original])
                .unwrap_err()
                .contains("duplicate id")
        );
    }
    #[test]
    fn diagnostics_name_the_pack() {
        for malformed in [
            r#"{"id":"bad.item","magic":{}}"#,
            r#"{"id":"bad.item","gadget":{"scent_m":5,"drop_m":1},"bogus":true}"#,
            r#"{"id":"bad.item","requires":["nowhere.x"],"gadget":{"scent_m":5,"drop_m":1}}"#,
            r#"{"id":"bad.item","art":{"family":"unknown","radius_m":2,"pivot":"eye","triangles":700,"clip":"still"}}"#,
        ] {
            assert!(
                Rules::read(&[("pack/path.json", malformed)])
                    .unwrap_err()
                    .contains("pack/path.json")
            );
        }
    }
    #[test]
    fn invalid() {
        assert!(
            Rules::read(&[(
                "wrong",
                r#"{"id":"x.y","gadget":{"scent_m":2,"drop_m":-1}}"#
            )])
            .unwrap_err()
            .contains("wrong")
        );
    }
}
#[cfg(test)]
mod pack_cases {
    include!(concat!(env!("OUT_DIR"), "/cases.rs"));
}
