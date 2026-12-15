//! The country roads predate the voyage. The main line ends outside the
//! moving gate. Shortcuts and working paths have their own lighter tread.
use crate::{P, p, worlds};
use std::sync::OnceLock;
pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/tracks.pack");

pub mod format;
use format::*;
#[cfg(test)]
mod tests;

#[derive(Clone, Copy)]
struct Mark {
    at: P,
    pressure: f32,
    width: f32,
}

struct Page {
    main: Box<[P]>,
    edges: Box<[[Mark; 2]]>,
    origin: P,
    width: usize,
    height: usize,
    offsets: Box<[u16]>,
    ids: Box<[u16]>,
}

fn take<const N: usize>(data: &mut &[u8]) -> [u8; N] {
    let (bytes, rest) = data.split_first_chunk().expect("incomplete track survey");
    *data = rest;
    *bytes
}

impl Page {
    fn read(data: &mut &[u8]) -> Self {
        let paths = take::<1>(data)[0] as usize;
        assert!((1..=MAX_PATHS).contains(&paths));
        let mut main = Vec::new();
        let mut edges = Vec::new();
        for i in 0..paths {
            let n = u16::from_le_bytes(take(data)) as usize;
            assert!((2..=MAX_POINTS).contains(&n));
            let mut last: Option<Mark> = None;
            for _ in 0..n {
                let at = p(
                    f32::from_le_bytes(take(data)),
                    f32::from_le_bytes(take(data)),
                );
                let [load, cm] = take(data);
                assert!(at.x.is_finite() && at.z.is_finite() && load > 0 && cm > 0);
                let mark = Mark {
                    at,
                    pressure: load as f32 / 255.,
                    width: cm as f32 * 0.01,
                };
                if i == 0 {
                    main.push(at);
                }
                if let Some(a) = last {
                    assert!((0.001..=12.).contains(&a.at.dist(at)), "bad track span");
                    edges.push([a, mark]);
                }
                last = Some(mark);
            }
        }
        let origin = p(
            i16::from_le_bytes(take(data)) as f32,
            i16::from_le_bytes(take(data)) as f32,
        );
        let [w, h] = take(data);
        assert!(w > 0 && h > 0);
        let width = w as usize;
        let offsets: Box<[_]> = (0..=width * h as usize)
            .map(|_| u16::from_le_bytes(take(data)))
            .collect();
        assert!(offsets[0] == 0 && offsets.is_sorted());
        let ids = (0..*offsets.last().unwrap())
            .map(|_| {
                let id = u16::from_le_bytes(take(data));
                assert!((id as usize) < edges.len());
                id
            })
            .collect();
        Self {
            main: main.into(),
            edges: edges.into(),
            origin,
            width,
            height: h as usize,
            offsets,
            ids,
        }
    }

    #[inline]
    fn near(&self, q: P) -> &[u16] {
        let d = cell(q) - self.origin;
        if d.x < 0. || d.x >= self.width as f32 || d.z < 0. || d.z >= self.height as f32 {
            return &[];
        }
        let i = d.z as usize * self.width + d.x as usize;
        &self.ids[self.offsets[i] as usize..self.offsets[i + 1] as usize]
    }
}

fn page(seed: u64) -> &'static Page {
    static BANK: OnceLock<Box<[Page]>> = OnceLock::new();
    &BANK.get_or_init(|| {
        let bytes =
            crate::content::read("tracks", BUNDLED, FORMAT, LIMIT).expect("validate tracks");
        assert!(
            crate::content::compatible("tracks", &bytes, BUNDLED),
            "trade paths differ from the connected build"
        );
        let mut data = bytes.as_ref();
        let pages = worlds::installed()
            .iter()
            .map(|_| Page::read(&mut data))
            .collect();
        assert!(data.is_empty(), "trailing track data");
        pages
    })[worlds::slot(seed)]
}

/// In travel order from the town's inland exit to the dry gate approach.
pub fn road(seed: u64) -> &'static [P] {
    &page(seed).main
}

/// Horizontal metres to the closest centreline, saturated at 25 m.
pub fn distance(seed: u64, q: P) -> f32 {
    let survey = page(seed);
    let mut best = REACH * REACH;
    for &id in survey.near(q) {
        let [a, b] = survey.edges[id as usize];
        best = best.min(project(q, a.at, b.at).0);
    }
    best.sqrt()
}

/// Normalized historical wear. Continuously interpolate the pressure and
/// half-width along the tread. Adjacent spans must not count a trip twice.
pub fn wear(seed: u64, q: P) -> f32 {
    let survey = page(seed);
    let mut worn = 0f32;
    for &id in survey.near(q) {
        let [a, b] = survey.edges[id as usize];
        let (sq, t) = project(q, a.at, b.at);
        let width = a.width + t * (b.width - a.width);
        if sq < width * width {
            let u = sq.sqrt() / width;
            let pressure = a.pressure + t * (b.pressure - a.pressure);
            worn = worn.max(pressure * (1. - u * u * (3. - 2. * u)));
        }
    }
    worn
}

/// Legacy adapter. A traverse can cross the same latitude more than once.
/// Choose the first outbound crossing. Movement and cover need the polyline.
pub fn x(seed: u64, z: f32) -> f32 {
    let path = road(seed);
    if z <= path[0].z {
        return path[0].x;
    }
    let end = *path.last().unwrap();
    if z < end.z {
        for line in path.windows(2) {
            let (a, b) = (line[0], line[1]);
            if b.z >= z {
                return a.x + (b.x - a.x) * ((z - a.z) / (b.z - a.z));
            }
        }
    }
    end.x
}
