//! Bake the entire uninhabited island before considering a landing.
//! The survey needs no installed terrain, town or previous release.
use std::{env, fs};
#[cfg(test)]
use wire::valley::PAGES;
use wire::{
    P, country,
    harbor::{self, DECK, SEA},
    p, stream,
};

use format::*;
use wire::inlet::format;

// Reuse the catchment workshop's priority flood, D8 area and three storms.
#[derive(Clone, Copy)]
struct Sample {
    h: f32,
    climate: f32,
}
#[path = "../basin/flow.rs"]
mod flow;

mod access;
mod bays;
mod choices;
mod exterior;
mod geology;
mod habitat;
mod migration;
mod navigation;
mod outskirts;
mod plateau;
mod reserve;
mod river;
mod study;
#[cfg(test)]
mod tests;
mod verify;

fn ease(t: f32) -> f32 {
    let t = t.clamp(0., 1.);
    t * t * (3. - 2. * t)
}

fn mix(a: f32, b: f32, t: f32) -> f32 {
    a + t * (b - a)
}

fn point(i: usize) -> P {
    p(
        WEST + STEP * (i % WIDTH) as f32,
        SOUTH + STEP * (i / WIDTH) as f32,
    )
}

fn node(q: P) -> usize {
    assert!(inside(q), "outside inlet {q:?}");
    ((q.z - SOUTH) / STEP).round() as usize * WIDTH + ((q.x - WEST) / STEP).round() as usize
}

fn neighbors(i: usize) -> impl Iterator<Item = usize> {
    around(i, 1).filter(move |&j| j != i)
}

fn around(i: usize, radius: usize) -> impl Iterator<Item = usize> {
    let (x, z) = (i % WIDTH, i / WIDTH);
    (z.saturating_sub(radius)..=(z + radius).min(ROWS - 1)).flat_map(move |r| {
        (x.saturating_sub(radius)..=(x + radius).min(WIDTH - 1)).map(move |c| r * WIDTH + c)
    })
}

fn speed(v: f32) -> i16 {
    let n = (v * 1000.).round();
    assert!(n.abs() < 32768.);
    n as i16
}

fn code(h: f32) -> u16 {
    let n = ((h - SEA) * 500.).round() + 2250.;
    assert!(
        (0. ..NO_RIVER as f32).contains(&n),
        "elevation outside coding range: {h}"
    );
    n as u16
}

fn soil_code(soil: Soil) -> u32 {
    let fraction = |t: f32| {
        assert!(t.is_finite());
        (63. * t.clamp(0., 1.)).round() as u32
    };
    fraction(soil.moisture)
        | fraction(soil.fertility) << 6
        | fraction(soil.flood) << 12
        | fraction(soil.cover) << 18
}

#[derive(Clone, Copy)]
struct Cell {
    h: f32,
    stage: u16,
    velocity: [i16; 2],
    soil: Soil,
}

impl Cell {
    fn ground(h: f32) -> Self {
        Self {
            h,
            stage: NO_RIVER,
            velocity: [0; 2],
            soil: Soil::default(),
        }
    }
}

#[derive(Clone)]
struct Land {
    cells: Vec<Cell>,
    rivers: Vec<Vec<river::Section>>,
    wind: P,
    frame: Frame,
}

impl Land {
    fn height(&self, q: P) -> f32 {
        Triangle::at(q).unwrap().sample(|i| self.cells[i].h)
    }

    fn water(&self, q: P) -> Option<f32> {
        let tri = Triangle::at(q)?;
        let level = tri.stage(|i| self.cells[i].stage)?;
        (level > self.height(q)).then_some(level)
    }

    fn grade(&self, i: usize) -> f32 {
        neighbors(i)
            .map(|j| (self.cells[i].h - self.cells[j].h).abs() / point(i).dist(point(j)))
            .fold(0., f32::max)
    }

    fn write(&self, seed: u64, s: Site, out: &mut Vec<u8>) {
        let start = out.len();
        out.extend(seed.to_le_bytes());
        for q in [
            s.origin,
            s.landing,
            s.beacon,
            s.wheel,
            s.bridge,
            s.across,
            s.well,
            s.market,
            s.exit,
            self.frame.origin,
            self.frame.north,
        ] {
            out.extend(q.x.to_le_bytes());
            out.extend(q.z.to_le_bytes());
        }
        assert_eq!(out.len(), start + HEADER);
        for c in &self.cells {
            out.extend(code(c.h).to_le_bytes());
            out.extend(&soil_code(c.soil).to_le_bytes()[..3]);
        }
        assert_eq!(out.len(), start + INDEX);
        let mut count = 0u16;
        for group in self.cells.chunks(32) {
            let mut mask = 0u32;
            for (bit, c) in group.iter().enumerate() {
                if c.stage != NO_RIVER {
                    mask |= 1 << bit;
                }
            }
            out.extend(mask.to_le_bytes());
            out.extend(count.to_le_bytes());
            count += mask.count_ones() as u16;
        }
        assert!(
            count as usize <= STATIONS,
            "river table full on {seed}: {count}"
        );
        assert_eq!(out.len(), start + WATER);
        for c in self.cells.iter().filter(|c| c.stage != NO_RIVER) {
            out.extend(c.stage.to_le_bytes());
            out.extend(c.velocity[0].to_le_bytes());
            out.extend(c.velocity[1].to_le_bytes());
        }
        out.resize(start + PAGE, 0);
        assert_eq!(out.len() - start, PAGE);
    }
}

#[derive(Clone)]
struct Survey {
    rock: Vec<geology::Rock>,
    land: Land,
    origin: P,
}

impl Survey {
    fn new(seed: u64) -> Self {
        Self::sized(seed, 0)
    }

    fn sized(seed: u64, extra: u8) -> Self {
        let mut rock = geology::sized(seed, extra);
        let land = river::drain(seed, &mut rock);
        let origin = geology::high_ground(&land);
        Self { rock, land, origin }
    }

    // A transient loss of supply leaves the old bed and long-term soil
    // intact. Re-evaluate the current and available wheel power together.
    fn reduce_flow(&self, catchment: usize) -> Self {
        let mut changed = self.clone();
        for station in &mut changed.land.rivers[catchment] {
            station.discharge *= 0.05;
        }
        for (c, r) in changed.land.cells.iter_mut().zip(&changed.rock) {
            c.h = r.h;
        }
        river::carve(&mut changed.land);
        changed
    }

    // Reproject the very same basement and channel sections. Interpolating
    // a narrow wet bed twice would introduce dams when the axes rotate.
    fn project(&self, frame: Frame) -> Land {
        let rotate = |d: P| frame.game(frame.origin + d);
        let cells = (0..CELLS)
            .map(|i| {
                let q = frame.geographic(point(i));
                let Some(tri) = Triangle::at(q) else {
                    return Cell::ground(country::SEABED);
                };
                let mut cell = Cell::ground(elevation(code(tri.sample(|j| self.rock[j].h))));
                let sample = |field: fn(Soil) -> f32| {
                    (63. * tri.sample(|j| field(self.land.cells[j].soil))).round() / 63.
                };
                cell.soil = Soil {
                    moisture: sample(|s| s.moisture),
                    fertility: sample(|s| s.fertility),
                    flood: sample(|s| s.flood),
                    cover: sample(|s| s.cover),
                };
                cell
            })
            .collect();
        let mut rivers = self.land.rivers.clone();
        for section in rivers.iter_mut().flatten() {
            section.at = frame.game(section.at);
        }
        let mut land = Land {
            cells,
            rivers,
            frame,
            wind: rotate(self.land.wind),
        };
        river::carve(&mut land);
        land
    }
}

/// A run of downstream constraints can invalidate an apparently usable port.
/// Test a different catchment on the same land before enlarging the basement.
/// Even the final proposal must pass the same terrain and navigation tests.
pub fn propose(seed: u64, proposal: u8, out: &mut Vec<u8>) -> bool {
    let survey = Survey::sized(seed, proposal / 2);
    let ports = navigation::harbors(&survey);
    // The coast ranking covers the whole island. Bound the detailed walking
    // searches by ranked offers, never by machine speed or thread scheduling.
    let ranked = ports.primary();
    let shortlist = &ranked[..ranked.len().min(640)];
    let mut closed = None;
    for _ in 0..=proposal % 2 {
        match choices::search(&survey, shortlist, closed, false) {
            Ok((land, plan)) => {
                if proposal % 2 == 1 && closed.is_none() {
                    closed = Some(plan.port.geographic());
                    continue;
                }
                land.write(seed, plan.site, out);
                verify::certify(seed, &land, &plan, Page(&out[out.len() - PAGE..]));
                return true;
            }
            Err(rejected) => {
                eprintln!(
                    "no settlement on {seed}, {} of {} coastal candidates, {rejected:?}",
                    shortlist.len(),
                    ranked.len()
                );
                return false;
            }
        }
    }
    false
}

pub fn build_page(seed: u64, out: &mut Vec<u8>) -> bool {
    propose(seed, 0, out)
}

pub fn build() {
    let path = env::args_os().nth(1).expect("inlet OUTFILE");
    if path == "--exterior" {
        outskirts::audit(
            &fs::read(env::args_os().nth(2).expect("inlet --exterior INLET_PACK")).unwrap(),
        );
        return;
    }
    if path == "--capacity" {
        study::capacity();
        return;
    }
    if path == "--study" || path == "--audit" || path == "--audit-ids" {
        study::run(path == "--study", path == "--audit-ids");
        return;
    }
    fs::write(path, bake()).unwrap();
}

pub fn bake() -> Vec<u8> {
    try_bake(|_| 0).unwrap_or_else(|seed| panic!("failed survey {seed}"))
}

pub fn try_bake(proposal: impl Fn(u64) -> u8) -> Result<Vec<u8>, u64> {
    let length = wire::worlds::installed().len() * PAGE + 40;
    let mut out = Vec::with_capacity(length);
    out.extend(FORMAT);
    for &seed in wire::worlds::installed() {
        if !propose(seed, proposal(seed), &mut out) {
            return Err(seed);
        }
    }
    out.extend(blake3::hash(&out).as_bytes());
    assert!(out.len() <= 80_000_000);
    assert_eq!(out.len(), length);
    Ok(out)
}
