//! A clipped refinement of the inlet. Surface water and watershed history
//! remain upstream facts even where people subsequently compact the ground.
use super::*;

#[derive(Clone)]
pub(super) struct Land {
    pub grid: Grid,
    pub site: Site,
    pub natural: Vec<f32>,
    pub height: Vec<f32>,
    pub river: Vec<Option<f32>>,
    pub soil: Vec<inlet::Soil>,
    pub runoff: Vec<f32>,
    pub deck: Block,
    pub floor: Vec<f32>,
    pub grade: Vec<f32>,
    pub open: Vec<bool>,
}

pub(super) fn neighbors(i: usize) -> impl Iterator<Item = (usize, bool)> {
    let (x, z) = (i % WIDTH, i / WIDTH);
    (z.saturating_sub(1)..=(z + 1).min(ROWS - 1)).flat_map(move |row| {
        (x.saturating_sub(1)..=(x + 1).min(WIDTH - 1)).filter_map(move |col| {
            let j = row * WIDTH + col;
            (j != i).then_some((j, row != z && col != x))
        })
    })
}

// D8 contributing area in square metres, within the fine rectangle only.
// Inlet flood risk still accounts for runoff arriving from outside this patch.
fn drainage(height: &[f32]) -> Vec<f32> {
    let mut order: Vec<_> = (0..CELLS).collect();
    order.sort_unstable_by(|&a, &b| height[b].total_cmp(&height[a]).then(a.cmp(&b)));
    let mut area = vec![SPACING * SPACING; CELLS];
    for i in order {
        let mut outlet = i;
        let mut best = 0.;
        for (j, diag) in neighbors(i) {
            let drop = (height[i] - height[j])
                * if diag {
                    std::f32::consts::FRAC_1_SQRT_2
                } else {
                    1.
                };
            if drop > best {
                outlet = j;
                best = drop;
            }
        }
        if outlet != i {
            area[outlet] += area[i];
        }
    }
    area.into_iter().map(|a| a / (a + 5.)).collect()
}

fn slopes(floor: &[f32]) -> Vec<f32> {
    let mut peak = vec![0f32; CELLS];
    for z in 0..ROWS - 1 {
        for x in 0..WIDTH - 1 {
            let a = z * WIDTH + x;
            let b = a + WIDTH + 1;
            for corner in [a + 1, a + WIDTH] {
                let u = floor[corner] - floor[a];
                let v = floor[corner] - floor[b];
                let grade = (u * u + v * v).sqrt() / SPACING;
                for i in [a, corner, b] {
                    peak[i] = peak[i].max(grade);
                }
            }
        }
    }
    peak
}

impl Land {
    pub fn point(&self, i: usize) -> P {
        self.grid.point(i)
    }

    pub fn node(&self, q: P) -> usize {
        assert!(self.grid.contains(q), "outside town {q:?}");
        let d = (q - self.site.origin + HALF) * (1. / SPACING);
        d.z.round() as usize * WIDTH + d.x.round() as usize
    }

    pub fn patch(&self, at: P, half: P) -> impl Iterator<Item = usize> + use<> {
        let d = at - self.site.origin + HALF;
        let lo = (d - half) * (1. / SPACING);
        let hi = (d + half) * (1. / SPACING);
        let xs = lo.x.ceil() as usize..((hi.x.floor() + 1.) as usize).min(WIDTH);
        let zs = lo.z.ceil() as usize..((hi.z.floor() + 1.) as usize).min(ROWS);
        zs.flat_map(move |row| xs.clone().map(move |x| row * WIDTH + x))
    }

    pub fn level(&self, q: P) -> f32 {
        self.grid.sample(q, |i| self.height[i])
    }

    pub fn surface(&self, q: P) -> f32 {
        let h = self.level(q);
        if self.deck.contains(q, 0.) {
            h.max(self.deck.top)
        } else {
            h
        }
    }

    pub fn margin(&self, q: P) -> f32 {
        let d = q - self.site.origin;
        (HALF.x - d.x.abs()).min(HALF.z - d.z.abs())
    }

    #[cfg(test)]
    pub fn survey(seed: u64, site: Site) -> Self {
        Self::try_survey(seed, site).expect("no dry bank bearings")
    }

    pub(super) fn try_survey(seed: u64, site: Site) -> Option<Self> {
        let grid = Grid(site.origin);
        let cells = (0..CELLS).map(|i| grid.point(i));
        let natural: Vec<_> = cells
            .clone()
            .map(|q| inlet::height(seed, q).expect("town outside inlet"))
            .collect();
        let runoff = drainage(&natural);
        let mut land = Self {
            grid,
            site,
            height: natural.clone(),
            natural,
            runoff,
            river: cells.clone().map(|q| inlet::water(seed, q)).collect(),
            soil: cells.map(|q| inlet::soil(seed, q)).collect(),
            deck: Block::default(),
            floor: vec![],
            grade: vec![],
            open: vec![],
        };
        land.deck = land.crossing()?;
        land.approaches();
        land.plinth(mill(site).block, mill(site).door);
        for block in &civic(site, land.deck)[..2] {
            land.plinth(*block, block.center);
        }
        land.evaluate();
        Some(land)
    }

    // From the surveyed crossing, find the shortest economical level span
    // with dry bearings on *both* sides. Price timber and abutment cut/fill.
    fn crossing(&self) -> Option<Block> {
        let s = self.site;
        let side = p(-s.across.z, s.across.x);
        let candidates = (6..=15).filter_map(|n| {
            let span = n as f32 * SPACING;
            let mut levels = Vec::new();
            let mut stability = 0.;
            for sign in [-1., 1.] {
                let end = s.bridge + s.across * (sign * span);
                for j in -3..=3 {
                    let q = end + side * (j as f32 * SPACING);
                    if self.margin(q) < 2.5 {
                        return None;
                    }
                    let i = self.node(q);
                    if self.river[i].is_some() || self.height[i] < DRY {
                        return None;
                    }
                    levels.push(self.height[i]);
                    // Price a metre of stable bearing, including the
                    // upstream and downstream corners of the timber sill.
                    let outer = self.level(q + s.across * sign);
                    let inner = self.level(q - s.across * sign);
                    stability += (outer - self.height[i]).abs()
                        + 0.55 * (inner - self.height[i]).abs()
                        + 0.18 * self.soil[i].flood;
                }
            }
            let mut deck = bridge_block(s, span, levels.iter().sum::<f32>() / levels.len() as f32);
            let water = self
                .patch(s.bridge, deck.half)
                .filter_map(|i| self.river[i])
                .reduce(f32::max)?;
            deck.top = deck.top.max(water + 0.44);
            let excavation = levels.iter().map(|h| (h - deck.top).abs()).sum::<f32>();
            let cost = span * 0.12 + (stability + excavation) / levels.len() as f32;
            Some((cost, deck))
        });
        candidates
            .min_by(|a, b| a.0.total_cmp(&b.0))
            .map(|(_, deck)| deck)
    }

    // Leave a flush joint. Outwards, only cut or fill where the existing
    // slope exceeds a 1:5 approach. Keep all grading short of the study rim.
    fn tie(&mut self, joint: Block) {
        for i in self.patch(joint.center, joint.half + square(5.)) {
            let q = self.point(i);
            if self.river[i].is_some() || self.margin(q) <= 2. {
                continue;
            }
            let d = q - joint.center;
            let x = (d.x.abs() - joint.half.x).max(0.);
            let z = (d.z.abs() - joint.half.z).max(0.);
            let distance = (x * x + z * z).sqrt();
            let limit = 0.20 * distance;
            let target = self.height[i].clamp(joint.top - limit, joint.top + limit);
            let weight = (5. - distance)
                .clamp(0., 1.)
                .min((self.margin(q) - 2.).clamp(0., 1.));
            self.height[i] += weight * (target - self.height[i]);
        }
    }

    fn approaches(&mut self) {
        let deck = self.deck;
        let along = self.site.across * deck.half.x.max(deck.half.z);
        let bearing = if along.x == 0. {
            p(2., 0.5)
        } else {
            p(0.5, 2.)
        };
        for sign in [-1., 1.] {
            self.tie(Block {
                center: deck.center + along * sign,
                half: bearing,
                top: deck.top,
            });
        }
        for i in self.patch(deck.center, deck.half) {
            if self.river[i].is_none() {
                self.height[i] = self.height[i].min(deck.top);
            }
        }
        self.tie(Block {
            center: self.site.landing,
            half: p(2., 0.5),
            top: harbor::DECK,
        });
    }

    // Dry stone courses absorb relief at the wall. Bench the interior
    // towards the sill without bulldozing occupied paths at the perimeter.
    fn plinth(&mut self, block: Block, door: P) {
        let level = self.level(block.center) * 0.4 + self.level(door) * 0.6;
        for i in self.patch(block.center, block.half) {
            let q = self.point(i);
            if self.river[i].is_some() || self.margin(q) <= 2. {
                continue;
            }
            let d = q - block.center;
            let inset = (block.half.x - d.x.abs()).min(block.half.z - d.z.abs());
            let weight = (inset / 0.85).clamp(0., 1.);
            self.height[i] += (level - self.height[i]) * weight;
        }
    }

    // The public mill follows the wheel instead of bidding for a flat
    // threshold. Its wall can fall between two survey vertices. Seat the
    // masonry against the finished lane using the same triangle weights as
    // the walking surface, without changing any ground outside the wall.
    pub(super) fn threshold(&mut self, lot: Lot) {
        let sill = lot.door - (lot.door - lot.block.center).unit();
        let rise = self.level(sill) - self.level(lot.door);
        if rise.abs() <= 0.26 {
            return;
        }
        let weight = |i| {
            let q = self.point(i);
            if !lot.block.contains(q, 0.) || self.margin(q) <= 2. || self.river[i].is_some() {
                return 0.;
            }
            ((1.25 - q.dist(sill)) / 0.75).clamp(0., 1.)
        };
        let support = self.grid.sample(sill, weight);
        assert!(support > 0., "unsupported threshold at {sill:?}");
        let lift = (rise.clamp(-0.20, 0.20) - rise) / support;
        let stones: Vec<_> = self
            .patch(sill, square(1.25))
            .map(|i| (i, weight(i)))
            .collect();
        for (i, w) in stones {
            self.height[i] += lift * w;
        }
    }

    fn evaluate(&mut self) {
        let obstacles = civic(self.site, self.deck);
        self.floor = (0..CELLS).map(|i| self.surface(self.point(i))).collect();
        self.grade = slopes(&self.floor);
        self.open = (0..CELLS)
            .map(|i| {
                let q = self.point(i);
                self.floor[i] >= DRY
                    && self.grade[i] <= GRADE
                    && (self.river[i].is_none() || self.deck.contains(q, 0.))
                    && !obstacles.iter().any(|b| b.contains(q, PAD))
            })
            .collect();
    }

    pub fn finish(&mut self, lots: &mut [Lot], wear: &[u8]) {
        for lot in lots.iter_mut() {
            if lot.trade != Trade::Mill {
                self.plinth(lot.block, lot.door);
            }
            lot.block.top += self.level(lot.block.center);
        }
        // Slight compaction of busy, moist ground. Never sink a bearing,
        // narrow the dry beach, move a stream or disturb the two-metre joint.
        for (i, &tread) in wear.iter().enumerate() {
            if tread == 0 || self.river[i].is_some() {
                continue;
            }
            let q = self.point(i);
            if self.margin(q) <= 2.
                || self.deck.contains(q, 1.)
                || rect(self.site.landing, p(2.5, 1.)).contains(q, 0.01)
            {
                continue;
            }
            let depth = (0.013 + 0.019 * self.soil[i].moisture) * (tread as f32 / 255.);
            // A rut on the downslope edge must not turn a walked triangle
            // into a step. Both axis differences can change by this depth.
            let headroom = (GRADE - self.grade[i]).max(0.) * SPACING * 0.70;
            self.height[i] -= depth.min(headroom).min((self.height[i] - DRY).max(0.));
        }
        for &lot in lots.iter() {
            self.threshold(lot);
        }
        self.evaluate();
    }
}
