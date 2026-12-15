//! The network is a consumer of finished land. It cannot excavate, fill,
//! plant, move a wall or ask for a different island.
use wire::terrain::format::{LIGHT_HALF, MARKET_HALF, WELL_HALF, WHEEL_HALF};
use wire::{Block, P, basin, harbor, haven, inlet, p, region, terrain, valley};

// A 0.31 m capsule can drift on the tread. Turning with a load needs the
// full grip radius, including the far face of the cargo, clear of masonry.
pub(super) const CLEAR: f32 = harbor::HANDS + harbor::RADIUS + 0.06;
pub(super) const GRADE: f32 = 0.48;
const SIDE: f32 = 0.65;
const CROSS: f32 = 0.55;
const STRIDE: f32 = 0.125;

pub(super) trait Land {
    fn dry(&self, q: P) -> Option<f32>;
    fn drag(&self, q: P) -> f32;
    fn blocks(&self) -> &[Block];
}

pub(super) struct Island {
    pub seed: u64,
    pub habitat: &'static haven::Site,
    pub start: P,
    pub end: P,
    pub blocks: Vec<Block>,
}

impl Island {
    pub fn new(seed: u64) -> Self {
        let site = inlet::site(seed);
        let end = valley::gates(seed)[0].center - p(0., 3.);
        let mut blocks = valley::walls(seed).to_vec();
        blocks.extend_from_slice(terrain::plots(seed));
        blocks.push(terrain::town::bridge(seed));
        blocks.extend(terrain::town::rails(seed));
        for (center, half) in [
            (site.market, MARKET_HALF),
            (site.well, WELL_HALF),
            (site.beacon, LIGHT_HALF),
            (site.wheel, WHEEL_HALF),
        ] {
            blocks.push(Block {
                center,
                half,
                top: 0.,
            });
        }
        Self {
            seed,
            habitat: haven::site(seed),
            start: site.exit,
            end,
            blocks,
        }
    }
}

impl Land for Island {
    fn dry(&self, q: P) -> Option<f32> {
        let y = region::height(self.seed, q.x, q.z);
        (y >= harbor::SEA + 0.15
            && inlet::water(self.seed, q).is_none()
            && !(self.habitat.wet(q) > 0. && y < self.habitat.water_y + 0.12))
            .then_some(y)
    }

    fn drag(&self, q: P) -> f32 {
        let soil = basin::island_soil(self.seed, q.x, q.z).expect("inside the survey");
        let shore = inlet::soil(self.seed, q);
        let land = self.habitat;
        // Soft shoulders, concentrated drainage, brush and growing crops
        // discourage traffic before the individual trunks are placed.
        0.44 * soil.damp.powi(2)
            + 1.65 * soil.runoff.powi(2)
            + 0.58 * land.forest(q).max(shore.cover).powi(2)
            + 0.9 * land.wet(q).max(shore.flood)
            + 1.5 * f32::from(land.field(q))
    }

    fn blocks(&self) -> &[Block] {
        &self.blocks
    }
}

// Separating axes of a segment and the clearance-expanded rectangle. A
// narrow wall can lie entirely between consecutive terrain observations.
fn obstructed(a: P, b: P, blocks: &[Block]) -> bool {
    let mid = (a + b) * 0.5;
    let v = (b - a) * 0.5;
    blocks.iter().any(|block| {
        let d = mid - block.center;
        let r = block.half + p(CLEAR, CLEAR);
        d.x.abs() <= r.x + v.x.abs()
            && d.z.abs() <= r.z + v.z.abs()
            && (d.x * v.z - d.z * v.x).abs() <= r.x * v.z.abs() + r.z * v.x.abs()
    })
}

#[derive(Clone, Copy, Debug, Default)]
pub(super) struct Journey {
    pub length: f32,
    pub effort: f32,
    pub foot: f32,
    pub ascent: f32,
    pub grade: f32,
    pub cross: f32,
}

impl Journey {
    // Changing direction under load takes extra steps. Both the search
    // and the final accounting must include the same cost of turning.
    pub fn turn(before: P, after: P) -> Self {
        let bend = (1. - before.dot(after)).max(0.);
        let loss = bend * (1. + bend);
        Self {
            effort: 2.8 * loss,
            foot: 1.1 * loss,
            ..Self::default()
        }
    }

    // Equivalent metres of level, dry walking. The trade cycle combines
    // climbing with goods and braking with a return load. A light runner
    // pays much less for the same grade, particularly across a contour.
    pub fn step(&mut self, run: f32, rise: f32, cross: f32, drag: f32) {
        let g = rise / run;
        let side = cross * cross;
        self.length += run;
        self.effort += run
            * (1. + drag + 2.8 * side + 21. * g.max(0.).powi(2) + 16. * g.min(0.).powi(2))
            + 1.6 * rise.max(0.)
            + 0.55 * (-rise).max(0.);
        self.foot += run * (1. + 0.53 * drag + 0.8 * side + 3.5 * g * g) + 0.6 * rise.max(0.);
        self.ascent += rise.max(0.);
        self.grade = self.grade.max(g.abs());
        self.cross = self.cross.max(cross.abs());
    }

    pub fn add(&mut self, other: Self) {
        self.length += other.length;
        self.effort += other.effort;
        self.foot += other.foot;
        self.ascent += other.ascent;
        self.grade = self.grade.max(other.grade);
        self.cross = self.cross.max(other.cross);
    }
}

/// Check the whole chord, including its ends, on the actual triangles.
/// Averaging endpoint heights alone would miss a narrow stream or a step.
pub(super) fn span(land: &impl Land, a: P, b: P) -> Option<Journey> {
    let v = b - a;
    let length = v.len();
    if length < 0.001 || obstructed(a, b, land.blocks()) {
        return None;
    }
    let across = p(-v.z, v.x) * (1. / length);
    let n = (length / STRIDE).ceil() as usize;
    let run = length / n as f32;
    let mut last = [0.; 3];
    let mut out = Journey::default();
    for i in 0..=n {
        let q = a + v * (i as f32 / n as f32);
        let h = [
            land.dry(q)?,
            land.dry(q + across * SIDE)?,
            land.dry(q - across * SIDE)?,
        ];
        land.dry(q + across * CLEAR)?;
        land.dry(q - across * CLEAR)?;
        let side = (h[1] - h[0]).abs().max((h[2] - h[0]).abs()) / SIDE;
        if side > CROSS {
            return None;
        }
        if i != 0 {
            for j in 0..3 {
                let grade = (h[j] - last[j]).abs() / run;
                if grade > GRADE {
                    return None;
                }
                out.grade = out.grade.max(grade);
            }
            out.step(run, h[0] - last[0], side, land.drag(q));
        }
        last = h;
    }
    Some(out)
}

pub(super) fn measure(land: &impl Land, path: &[P]) -> Option<Journey> {
    let mut total = Journey::default();
    for pair in path.windows(2) {
        total.add(span(land, pair[0], pair[1])?);
    }
    for bend in path.windows(3) {
        total.add(Journey::turn(
            (bend[1] - bend[0]).unit(),
            (bend[2] - bend[1]).unit(),
        ));
    }
    Some(total)
}
