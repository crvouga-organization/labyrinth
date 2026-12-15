use super::*;

/// The scale is shared with Rapier. Reuse a small set of physical sizes:
/// no new collision mesh is cooked per visit to a quiet headland.
const FEET: [u8; 12] = [5, 8, 11, 15, 20, 27, 36, 50, 68, 92, 125, 158];
fn height(seed: u64, q: P) -> f32 {
    region::height(seed, q.x, q.z)
}
// Preserve the spatial terms for full-width world IDs. Directly adding
// such a seed to metre-scale coordinates erases them at f32 precision.
fn phase(k: u64) -> f32 {
    TAU * ((k >> 40) as f32 / 16_777_216.)
}
fn unit(k: u64) -> P {
    let a = phase(k);
    p(a.cos(), a.sin())
}

#[test]
fn full_width_world_identity_preserves_local_slope_variation() {
    for seed in [0, 7, 1 << 61, u64::MAX] {
        let a = phase(stream(seed, 0x726f636b));
        assert!((0. ..TAU).contains(&a));
        assert_ne!(a, a + 0.036);
    }
}

fn wall_distance(q: P, b: &wire::Block) -> f32 {
    let r = q - b.center;
    (r.x.abs() - b.half.x)
        .max(0.)
        .hypot((r.z.abs() - b.half.z).max(0.))
}
fn triangle_grade(seed: u64, q: P) -> P {
    let grade = |axis: P| (height(seed, q + axis) - height(seed, q - axis)) * 0.5;
    p(grade(p(1., 0.)), grade(p(0., 1.)))
}

/// A dry route across each active bay must remain wide enough for a
/// traveler and their held load even when the adjoining courts are linked.
fn lane(q: P, seed: u64) -> f32 {
    let Some(i) = grid::index(q) else { return 99. };
    let r = q - grid::centre(i);
    let exits = valley::bays(seed)[i];
    if exits == 0 {
        return 99.;
    }
    let mut clear = r.len();
    for (d, (x, z)) in grid::EDGES.into_iter().enumerate() {
        if exits & (1 << d) == 0 {
            continue;
        }
        let ray = p(x as f32, z as f32);
        clear = clear.min((r - ray * r.dot(ray).max(0.)).len());
    }
    clear
}

#[derive(Clone, Copy)]
struct Space {
    at: P,
    radius: f32,
}
struct Neighborhood {
    occupied: Vec<Vec<Space>>,
    walls: Vec<Vec<wire::Block>>,
}
impl Neighborhood {
    fn overlap(&self, q: P, r: f32) -> bool {
        let (x, z) = region::key(q);
        let visit = |k| {
            regrowth::address(k)
                .is_some_and(|i| self.occupied[i].iter().any(|a| a.at.dist(q) < a.radius + r))
        };
        for i in x - 1..=x + 1 {
            for j in z - 1..=z + 1 {
                if visit((i, j)) {
                    return true;
                }
            }
        }
        false
    }
    fn enter(&mut self, at: P, radius: f32) {
        self.occupied[regrowth::address(region::key(at)).unwrap()].push(Space { at, radius });
    }
    fn exposure(&self, q: P) -> f32 {
        let Some(i) = regrowth::address(region::key(q)) else {
            return 99.;
        };
        self.walls[i]
            .iter()
            .map(|b| wall_distance(q, b))
            .fold(99., f32::min)
    }
}
pub(super) struct Survey<'a> {
    seed: u64,
    trees: &'a [bower::Plant],
    rocks: &'a [skerries::Outcrop],
    stock: Neighborhood,
    roots: Vec<Instance>,
}
impl<'a> Survey<'a> {
    pub(super) fn grow(
        seed: u64,
        trees: &'a [bower::Plant],
        rocks: &'a [skerries::Outcrop],
    ) -> Vec<Instance> {
        let mut ground = Self {
            seed,
            trees,
            rocks,
            stock: Neighborhood {
                occupied: vec![Vec::new(); regrowth::CELLS],
                walls: vec![Vec::new(); regrowth::CELLS],
            },
            roots: Vec::new(),
        };
        let mut woods = Vec::new();
        for z in grove::Z {
            for x in grove::X {
                let i = regrowth::address((x, z)).unwrap();
                let center = region::corner((x, z)) + p(16., 16.);
                ground.stock.walls[i] = valley::walls(seed)
                    .iter()
                    .copied()
                    .filter(|b| b.contains(center, 30.))
                    .collect();
                for tree in grove::trees(seed, (x, z)) {
                    ground.stock.enter(tree.pos, tree.radius() + 0.6);
                    woods.push(tree);
                }
            }
        }
        ground.fracture();
        ground.shoots(&woods);
        ground.reefs();
        ground.understorey();
        ground.banks(&woods);
        ground.roots
    }

    fn free(&self, q: P, r: f32, bank: bool) -> bool {
        let seed = self.seed;
        if regrowth::address(region::key(q)).is_none() {
            return false;
        }
        let gate = valley::gates(seed)[0];
        let lock = valley::lock::site(seed);
        let edge = haven::site(seed);
        let site = wire::inlet::site(seed);
        let town = q - site.origin;
        let channel = q - site.landing;
        let entry = harbor::boat(seed, 0);
        // Preserve body swept volumes, open landing pads on both sides of a
        // counterweight and the entire extent of each leaf through its swing.
        let court = q - lock.gate.center;
        if (court.x.abs() < 11. + r && (-16. - r..4. + r).contains(&court.z))
            || q.dist(lock.shortcut.center) < 5. + r
            || valley::wicket::sites(seed)
                .iter()
                .any(|w| w.center.dist(q) < 4. + r)
            || gate.center.dist(q) < 8. + r
            || (q.x.abs() < 31. + r && (-44. - r..61. + r).contains(&q.z))
            || (!bank
                && town.x.abs() < wire::inlet::HALF.x + r
                && town.z.abs() < wire::inlet::HALF.z + r)
            || q.dist(site.beacon) < 4. + r
            || (channel.x.abs() < harbor::HALF.x + r + 0.5
                && q.z >= entry.z - harbor::HALF.z - r
                && channel.z < r)
            || wire::inlet::water(seed, q).is_some()
            || edge.wet(q) > 0.
            || edge.field(q)
            || lane(q, seed) < 1.07 + r
            || wire::tracks::distance(seed, q) < 2.6 + r
        {
            return false;
        }
        !self.stock.overlap(q, r)
    }

    // Resistant shelves fragment into a few large tors, broken backs and
    // angular scree. Let the outer cliffs penetrate their own retaining
    // masonry, while preserving the hollows through which people can walk.
    fn fracture(&mut self) {
        let strike = phase(stream(self.seed, 0x726f636b));
        for (id, wall) in valley::walls(self.seed).iter().enumerate() {
            let k = stream(self.seed, 0x44920 + id as u64);
            let mut d = Dice(k);
            let normal = if wall.half.x > wall.half.z {
                p(0., 1.)
            } else {
                p(1., 0.)
            };
            let lateral = p(normal.z, -normal.x);
            let a = valley::works(self.seed, wall.center - normal * 3.);
            let b = valley::works(self.seed, wall.center + normal * 3.);
            if a == b {
                continue;
            }
            let axis = normal * if a { 1. } else { -1. };
            let slope = triangle_grade(self.seed, wall.center).len();
            let dip = (wall.center.x * 0.036 + wall.center.z * 0.072 + strike).cos();
            if d.r() > 0.31 + 0.24 * dip + 0.47 * slope {
                continue;
            }
            let i = (5. + 3. * d.r() + 1.8 * dip + slope.min(1.) * 1.7) as usize;
            let scale = FEET[i.min(11)] as f32 / 16.;
            let q = wall.center + axis * (0.81 * scale + 1.2) + lateral * d.between(-1.8, 1.8);
            self.stone(q, scale, d.r() < 0.7, &mut d);
            for _ in 0..4 {
                let q = q + unit(stream(k, d.r().to_bits() as u64)) * scale * d.between(1., 1.7);
                let s = FEET[(d.r() * i.min(7) as f32) as usize] as f32 / 16.;
                self.stone(q, s, false, &mut d);
            }
        }
    }
    fn stone(&mut self, q: P, scale: f32, crag: bool, d: &mut Dice) {
        let index = if crag {
            usize::from(d.r() < 0.5)
        } else if scale > 1. {
            2 + usize::from(d.r() < 0.5)
        } else {
            4
        };
        let model = &self.rocks[index];
        let radius = model.radius * scale;
        if !self.free(q, radius * 0.91, false) {
            return;
        }
        let y = height(self.seed, q);
        let slope = triangle_grade(self.seed, q);
        let yaw = if slope.len() > 0.05 {
            slope.x.atan2(slope.z) + d.between(-0.53, 0.53)
        } else {
            d.r() * TAU
        };
        // Survey supports under both the foot and the uphill shoulder.
        let tangent = p(yaw.cos(), yaw.sin());
        let front = p(-tangent.z, tangent.x);
        let mut lower = y;
        for u in [-0.56, 0., 0.56] {
            for v in [-0.47, 0., 0.47] {
                let pt = q + (tangent * u + front * (v * model.half_depth)) * scale;
                lower = lower.min(height(self.seed, pt));
            }
        }
        let base = (y - model.bury * scale).min(lower - 0.08 * scale);
        if base + model.height * scale <= y.max(harbor::SEA) + scale * 0.24 {
            return;
        }
        self.roots.push(Instance {
            pos: q,
            base,
            yaw,
            scale,
            model: index as u8 + ROCK,
        });
        self.stock.enter(q, radius * 0.74);
    }
    fn shoots(&mut self, wood: &[region::Tree]) {
        let aspect = phase(stream(self.seed, 0x7368616465));
        // Colonisation is stronger in the lee of older walls and at low
        // joints where the original paving has broken open.
        for (i, &cell) in valley::bays(self.seed).iter().enumerate() {
            if cell == 0 {
                continue;
            }
            let q = grid::centre(i);
            let k = stream(self.seed, 0x6220 + i as u64);
            let mut d = Dice(k);
            let soil = basin::island_soil(self.seed, q.x, q.z).unwrap();
            let shelter = 0.5 + 0.5 * (q.x * 0.087 + aspect + q.z * 0.129).sin();
            let vigor = 0.47 * soil.damp + 0.15 * soil.runoff + 0.65 * shelter;
            if d.r() < 0.22 + vigor * 0.74 {
                for n in 0..3 {
                    let unit = unit(stream(k, 19 + n));
                    if self.plant(
                        q + unit * d.between(1.73, 2.75),
                        TREE,
                        d.between(0.78, 1.21),
                        &mut d,
                    ) {
                        break;
                    }
                }
            }
            if d.r() < 0.68 * vigor {
                let at = q + unit(stream(k, 218)) * d.between(2.2, 3.25);
                self.plant(at, SHRUB, d.between(0.66, 1.34), &mut d);
            }
        }
        for (i, tree) in wood.iter().enumerate() {
            let q = tree.pos;
            let k = stream(tree.seed, 0x371);
            let mut d = Dice(k);
            if i % 4 != 1 && d.r() > 0.21 {
                continue;
            }
            let t = q + unit(k) * d.between(1.45, 3.4);
            self.plant(t, SHRUB, d.between(0.63, 1.42), &mut d);
            if d.r() < 0.25 {
                self.plant(
                    q + unit(stream(k, 1)) * 5.,
                    TREE,
                    d.between(0.55, 0.91),
                    &mut d,
                );
            }
        }
    }
    fn plant(&mut self, q: P, kind: u8, size: f32, d: &mut Dice) -> bool {
        self.fit_plant(q, kind, size, d, None)
    }

    fn fit_plant(
        &mut self,
        q: P,
        kind: u8,
        size: f32,
        d: &mut Dice,
        bank: Option<&yards::Yards>,
    ) -> bool {
        let form = &self.trees[kind as usize];
        let scale = (size * 16.).round() / 16.;
        let span = form.radius * scale;
        let r = match kind {
            TREE => scale * 0.56,
            SHRUB => span * 0.64,
            _ => span * 0.19,
        };
        let clear = if let Some(yards) = bank {
            let reach = span + grove::SWAY;
            if !yards.near(q, -reach) || !yards.room(q, reach) || yards.soil(q).is_none() {
                return false;
            }
            reach
        } else {
            r
        };
        if !self.free(q, clear, bank.is_some()) {
            return false;
        }
        let y = height(self.seed, q);
        if y < harbor::SEA + 0.39 || triangle_grade(self.seed, q).len() > 0.69 {
            return false;
        }
        let gap = self.stock.exposure(q);
        if gap < clear || (kind == TREE && (gap < 1.37 || self.stock.overlap(q, span * 0.74))) {
            return false;
        }
        let yaw = TAU * d.r();
        let bed = if kind == TREE { 0.19 } else { 0.067 };
        let wash = triangle_grade(self.seed, q).len() * r;
        let base = y - bed * scale - wash * 0.72;
        self.roots.push(Instance {
            pos: q,
            base,
            yaw,
            scale,
            model: kind,
        });
        self.stock
            .enter(q, if kind == TREE { span * 0.72 } else { clear });
        true
    }

    // Let the stream disperse shoots onto its two banks. This pass runs last,
    // so restoring a tenant's beds cannot reshuffle distant crags or trees.
    fn banks(&mut self, woods: &[region::Tree]) {
        use wire::inlet::{self, HALF, STEP};
        let mut yards = yards::Yards::new(self.seed);
        for &tree in woods {
            yards.shelter(tree);
        }
        let lo = inlet::site(self.seed).origin - HALF;
        let mut proposals = Vec::new();
        let rows = (2. * HALF.z / STEP) as usize;
        let cols = (2. * HALF.x / STEP) as usize;
        for row in 0..rows {
            for col in 0..cols {
                let q = lo + p(col as f32 + 0.5, row as f32 + 0.5) * STEP;
                let Some(flow) = inlet::flow(self.seed, q) else {
                    continue;
                };
                if flow.len() < 0.001 {
                    continue;
                }
                let downstream = flow.unit();
                let side = p(-downstream.z, downstream.x);
                let key = stream(self.seed, 0x62616e6b + (row * cols + col) as u64);
                for (i, bank) in [side, side * -1.].into_iter().enumerate() {
                    let order = stream(key, i as u64);
                    let mut d = Dice(order);
                    let at = q + bank * d.between(1.25, 5.5) + downstream * d.between(-1., 1.);
                    if yards.near(at, 0.) {
                        proposals.push((order, at));
                    }
                }
            }
        }
        // Deterministic thinning over the whole reach, independent of which
        // end flows north. At most 64 more instanced LOD entities per town.
        proposals.sort_unstable_by_key(|&(order, _)| order);
        let limit = (self.roots.len() + 32).min(5099);
        for (key, q) in proposals {
            if self.roots.len() >= limit {
                break;
            }
            let Some(soil) = yards.soil(q) else { continue };
            let mut d = Dice(stream(key, 2));
            let vigour = (0.54 * soil.moisture + 0.46 * soil.fertility) * (1. - 0.62 * soil.flood);
            if d.r() > vigour {
                continue;
            }
            let kind = if d.r() < soil.cover * 0.74 {
                SHRUB
            } else {
                FERN
            };
            let scale = (0.45 + vigour * 0.72) * d.between(0.83, 1.12);
            self.fit_plant(q, kind, scale, &mut d, Some(&yards));
        }
    }

    fn reefs(&mut self) {
        for z in grove::Z {
            for x in grove::X {
                let center = region::corner((x, z));
                let tile = (z + 32) * 64 + x;
                let mut d = Dice(stream(self.seed, 0xc0a5700 + tile as u64));
                for _ in 0..15 {
                    let q = center + p(d.r(), d.r()) * 32.;
                    if valley::works(self.seed, q) {
                        continue;
                    }
                    let wet = region::sea_depth(self.seed, q);
                    let grade = triangle_grade(self.seed, q).len();
                    let y = height(self.seed, q);
                    let face = y < harbor::SEA + 3. && wet < 1.25;
                    if wet > 1.4 || (grade < 0.48 && !face) || d.r() > grade * 0.61 + 0.11 {
                        continue;
                    }
                    let i = (3. + d.r() * 7.).min(10.) as usize;
                    let s = FEET[i] as f32 / 16.;
                    self.stone(q, s, i > 6, &mut d);
                }
            }
        }
    }
    fn understorey(&mut self) {
        let count = self.roots.len();
        for i in 0..count {
            let parent = self.roots[i];
            let key = stream(self.seed, 0xad000 + i as u64);
            let mut d = Dice(key);
            let wet = basin::island_soil(self.seed, parent.pos.x, parent.pos.z)
                .unwrap()
                .damp;
            for t in 0..4 {
                if d.r() > 0.27 + 0.58 * wet {
                    continue;
                }
                let offset = match parent.model {
                    TREE => 3.1,
                    SHRUB => 0.97,
                    _ => 1.2,
                } * parent.scale;
                let q = parent.pos + unit(stream(key, t)) * (offset + d.between(0., 0.93));
                let kind = if d.r() < 0.32 && parent.model >= ROCK {
                    SHRUB
                } else {
                    FERN
                };
                self.plant(q, kind, d.between(0.46, 1.31), &mut d);
            }
        }
    }
}
