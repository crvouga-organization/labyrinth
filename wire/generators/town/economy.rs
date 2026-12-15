//! A cohort step represents twenty years of succession and one representative
//! trading season. No population target feeds back into births or investment.
use super::*;

pub(super) const COHORTS: u8 = 8;
const HOUSE: u16 = 8;
const REPAIR: u16 = 3;

/// The nursery, woodlot and mill are measured before the first claim.
/// Outputs are in food sacks per season and structural timbers.
const COVER_PER_BEAM: f32 = 86.;

struct Resources {
    nursery: u16,
    beams: u16,
    grist: u16,
    fertility: f32,
}

/// Connected marine shelf within a skiff's daily fishing radius, in m².
/// Flood from the mooring so a brackish hollow behind a headland cannot
/// subsidize the fleet. The radius is independent of the later town grid.
fn nursery_area(seed: u64, landing: P) -> f32 {
    const R: i32 = 35;
    const N: usize = (2 * R + 1) as usize;
    let mut visited = vec![false; N * N];
    let delta = harbor::berth(seed) - landing;
    let mut stack = vec![(delta.x.round() as i32, delta.z.round() as i32)];
    let mut area = 0.;
    while let Some((x, z)) = stack.pop() {
        if x * x + z * z > R * R {
            continue;
        }
        let i = (z + R) as usize * N + (x + R) as usize;
        if std::mem::replace(&mut visited[i], true) {
            continue;
        }
        let q = landing + p(x as f32, z as f32);
        let Some(y) = inlet::height(seed, q) else {
            continue;
        };
        let depth = harbor::SEA - y;
        if depth <= 0. {
            continue;
        }
        if (0.2..2.6).contains(&depth) && inlet::water(seed, q).is_none() {
            area += 1.;
        }
        stack.extend([(x - 1, z), (x + 1, z), (x, z - 1), (x, z + 1)]);
    }
    area
}

/// A town can bring logs in along both approaches to the pass. Credit only
/// live upland cover connected to the exit, discounted by actual haul length.
/// Ground inside the town is already included in the local woodlot.
fn upland_timber(seed: u64, site: inlet::Site) -> f32 {
    const R: i32 = 18;
    const N: usize = 2 * R as usize + 1;
    const STEP: f32 = 4.;
    let mut seen = vec![false; N * N];
    let key = |x: i32, z: i32| ((z + R) as usize) * N + (x + R) as usize;
    let mut queue = std::collections::VecDeque::from([(0_i32, 0_i32, 0)]);
    seen[key(0, 0)] = true;
    let mut timber = 0.;
    while let Some((x, z, haul)) = queue.pop_front() {
        let q = site.exit + p(x as f32 * STEP, z as f32 * STEP);
        let d = q - site.origin;
        if d.x.abs() > inlet::HALF.x || d.z.abs() > inlet::HALF.z {
            let land = inlet::soil(seed, q);
            timber += STEP * STEP * land.cover * (1. - land.flood) * (1. - haul as f32 / R as f32);
        }
        if haul + 1 >= R {
            continue;
        }
        let h = inlet::height(seed, q).unwrap();
        for (a, b) in [(1, 0), (-1, 0), (0, 1), (0, -1)] {
            let k = key(x + a, z + b);
            if seen[k] {
                continue;
            }
            let mid = q + p(a as f32, b as f32) * (STEP * 0.5);
            let to = mid + p(a as f32, b as f32) * (STEP * 0.5);
            let (Some(m), Some(y)) = (inlet::height(seed, mid), inlet::height(seed, to)) else {
                continue;
            };
            if m.min(y) > DRY
                && (m - h).abs().max((y - m).abs()) <= STEP * 0.5 * 0.38
                && inlet::water(seed, mid).is_none()
                && inlet::water(seed, to).is_none()
            {
                seen[k] = true;
                queue.push_back((x + a, z + b, haul + 1));
            }
        }
    }
    timber
}

impl Resources {
    fn survey(land: &Land, seed: u64) -> Self {
        // Fish follow the sea around the mooring. The land survey can stop
        // only a few metres offshore, well short of the actual nursery.
        let shelf = nursery_area(seed, land.site.landing);
        let mut timber = upland_timber(seed, land.site);
        let mut fertile = 0.;
        let mut dry = 0.;
        for (i, &height) in land.natural.iter().enumerate() {
            let area = SPACING * SPACING;
            if height > DRY && land.river[i].is_none() {
                let soil = land.soil[i];
                dry += area;
                timber += area * soil.cover;
                fertile += area * soil.fertility * (1. - soil.flood);
            }
        }
        let flow = inlet::flow(seed, land.site.wheel).expect("mill without a current");
        assert!(
            shelf > 0. && flow.z.abs() > 0. && dry > 0.,
            "island {seed} has insufficient founding resources: {shelf} m² tidal nursery, {dry} m² dry bank, current {flow:?}"
        );
        Self {
            // Diminishing returns as the nearshore fishing ground grows.
            nursery: (62. + 4.5 * shelf.sqrt()).round() as u16,
            beams: (timber / COVER_PER_BEAM).round() as u16,
            grist: (flow.z.abs() * 225.).round() as u16,
            fertility: fertile / dry,
        }
    }
}

// Beverton–Holt replenishment over a generation. The nursery limits the
// return from surviving breeders. An empty fishery cannot replenish itself.
fn replenish(stock: u16, capacity: u16, growth: f32) -> u16 {
    let (n, k) = (f32::from(stock), f32::from(capacity));
    (growth * k * n / (k + (growth - 1.) * n)).round() as u16
}

#[derive(Clone, Copy)]
pub(super) struct Venture {
    pub trade: Trade,
    pub key: u64,
}

struct Family {
    key: u64,
    capacity: u8,
}

pub(super) struct Economy {
    key: u64,
    price: u16,
    resources: Resources,
    fish: u16,
    timber: u16,
    cleared_m2: f32,
    rain: f32,
    buyers: u16,
    orders: [u16; 6],
    families: Vec<Family>,
    pub history: History,
    pub now: Generation,
}

fn share(total: u16, weights: &[u16]) -> Vec<u16> {
    // Cumulative integer division assigns every last sack exactly once.
    let sum = weights.iter().map(|&x| u32::from(x)).sum::<u32>().max(1);
    let mut value = 0;
    weights
        .iter()
        .map(|&weight| {
            let previous = value / sum;
            value += u32::from(total) * u32::from(weight);
            (value / sum - previous) as u16
        })
        .collect()
}

impl Economy {
    pub fn new(land: &Land, seed: u64, key: u64, price: u16) -> Self {
        let resources = Resources::survey(land, seed);
        Self {
            key,
            price,
            fish: resources.nursery,
            timber: resources.beams,
            cleared_m2: 0.,
            resources,
            rain: 0.,
            buyers: 0,
            orders: [0; 6],
            families: Vec::new(),
            history: History::default(),
            now: Generation::default(),
        }
    }

    /// The first two trades arrive together. Neither can reuse a prior roof.
    pub fn can_found(&self) -> bool {
        self.timber >= 2 * HOUSE
    }

    pub fn epoch(&self) -> u8 {
        self.history.generations.len() as u8 + 1
    }

    pub fn begin(&mut self) {
        let epoch = self.epoch();
        let year = stream(self.key, 0x7000 + u64::from(epoch));
        let prev = self.history.generations.last().copied().unwrap_or_default();
        self.now = Generation::default();
        let g = &mut self.now;
        for (i, (h, family)) in self
            .history
            .households
            .iter_mut()
            .zip(&mut self.families)
            .enumerate()
        {
            if h.residents == 0 {
                h.vacant_for += 1;
                continue;
            }
            let draw = |n| draw(stream(family.key, year), n);
            let n = h.residents;
            let security = (h.stores as f32 / n as f32).min(1.);
            let lost = (n as f32 * 0.31 + draw(1)) as u8;
            let born = ((n as f32 * (0.22 + security * 0.34) + draw(2)) as u8)
                .min(family.capacity - (n - lost));
            g.deaths += u16::from(lost);
            g.births += u16::from(born);
            h.residents = n + born - lost;
            h.stores /= 2; // only durable goods survive to the next cohort
            let insolvent = h.income < u16::from(n) && h.stores == 0;
            if i > terrain::INN && (h.residents < 2 || insolvent && draw(3) < 0.72) {
                g.departures += u16::from(h.residents);
                g.abandoned += 1;
                h.vacant_for = 1;
                h.residents = 0;
                h.stores = 0;
                h.income = 0;
                h.shortfall = 0;
                h.trips = 0;
            }
            // The two chartered public services can hire a successor.
            if i <= terrain::INN && h.residents < 2 {
                g.arrivals += u16::from(2 - h.residents);
                h.residents = 2;
            }
            g.carryover += h.stores;
            g.population += u16::from(h.residents);
        }

        let r = &self.resources;
        // Recruitment depends on the stock left after fishing. Salvage,
        // regrowth and paid imports constrain the next wave of construction.
        self.fish = replenish(self.fish, r.nursery, 8. + 9. * draw(year, 4));
        let woodlot = r
            .beams
            .saturating_sub((self.cleared_m2 / COVER_PER_BEAM) as u16);
        self.timber = (self.timber + woodlot * 2 / 5).min(r.beams)
            + prev.exports * self.price / 400
            + u16::from(g.abandoned);
        self.rain = 0.72 + 0.51 * draw(year, 3);
        let port = 24. + 0.18 * r.nursery as f32;
        self.buyers =
            (port * (0.72 + 0.56 * draw(year, 7)) * self.price as f32 * 0.01).round() as u16;
        // These are orders in sacks, not numbers of occupations. The value
        // of the next claimant falls as other families enter the same trade.
        let people = g.population;
        let inland = (r.fertility * 68.).round() as u16;
        let turnover = prev.harvest + prev.flour + prev.catch + prev.exports + prev.imports;
        self.orders[Trade::Fish as usize] = self.fish.min(self.buyers + people / 4);
        self.orders[Trade::Grain as usize] = r.grist.min(inland + people * 2 / 5);
        self.orders[Trade::Garden as usize] = inland * 2 / 3 + people / 3;
        self.orders[Trade::Market as usize] = (self.buyers + turnover) / 6 + people / 10;
    }

    /// Future coppice regrowth excludes roofs and cultivated parcels.
    pub fn clear(&mut self, land: &Land, block: Block) {
        self.cleared_m2 += land
            .patch(block.center, block.half)
            .map(|i| land.soil[i].cover * SPACING * SPACING)
            .sum::<f32>();
    }

    /// The first boat has a charter. Later merchants see actual haulage.
    pub fn shipments(&self) -> (u16, u16) {
        self.history
            .generations
            .last()
            .map_or((self.buyers, self.orders[Trade::Grain as usize]), |g| {
                (g.catch + g.imports, g.grain)
            })
    }

    pub fn vacant(&self) -> impl Iterator<Item = usize> + '_ {
        self.history
            .households
            .iter()
            .enumerate()
            .filter_map(|(i, h)| (h.vacant_for > 1).then_some(i))
    }

    /// Skilled households bid on unfilled orders. They may be formed by
    /// younger residents of a prosperous home or arrive with an overseas ship.
    pub fn next(&self) -> Option<Venture> {
        if self.timber < REPAIR || self.timber < HOUSE && self.vacant().next().is_none() {
            return None;
        }
        let mut firms = [0; 6];
        for h in &self.history.households {
            firms[h.work as usize] += u16::from(h.residents > 0);
        }
        let arrival = u64::from(self.now.built) + u64::from(self.now.reused);
        let key = stream(stream(self.key, 0x8000 + u64::from(self.epoch())), arrival);
        [Trade::Fish, Trade::Grain, Trade::Garden, Trade::Market]
            .into_iter()
            .map(|trade| {
                let i = trade as usize;
                let ability = 0.86 + 0.28 * draw(key, i as u64);
                let value = self.orders[i] as f32 * ability / (firms[i] + 1) as f32;
                (value, Venture { trade, key })
            })
            .max_by(|a, b| a.0.total_cmp(&b.0))
            .filter(|(value, _)| *value >= 8.2)
            .map(|(_, offer)| offer)
    }

    pub fn admit(&mut self, lot: usize, offer: Venture, workplace: P, work_m: u16, capacity: u8) {
        let epoch = self.epoch();
        let homes = &mut self.history.households;
        let family = Family {
            key: offer.key,
            capacity,
        };
        let g = &mut self.now;
        // A younger branch carries its own stores. No people or food are
        // created by moving out of a crowded, well-provisioned house.
        let (residents, stores) = if let Some(parent) = homes
            .iter_mut()
            .filter(|h| h.residents >= 6 && h.stores >= 2)
            .max_by_key(|h| (h.residents, h.stores))
        {
            parent.residents -= 2;
            parent.stores -= 2;
            (2, 2)
        } else {
            let n = capacity.min(3 + (stream(offer.key, 17) % 3) as u8);
            g.arrivals += u16::from(n);
            g.population += u16::from(n);
            (n, 0)
        };
        let mut home = Household {
            founded: epoch,
            residents,
            vacant_for: 0,
            stores,
            workplace,
            work_m,
            work: offer.trade,
            trips: 0,
            income: 0,
            shortfall: 0,
        };
        if lot == homes.len() {
            self.timber = self
                .timber
                .checked_sub(HOUSE)
                .expect("unfunded construction");
            g.built += 1;
            self.families.push(family);
            homes.push(home);
        } else {
            assert_eq!(homes[lot].residents, 0);
            self.timber -= REPAIR;
            g.reused += 1;
            home.founded = homes[lot].founded;
            self.families[lot] = family;
            homes[lot] = home;
        }
    }

    pub fn produce(&mut self, land: &Land) {
        let g = &mut self.now;
        let homes = &mut self.history.households;
        let mut catches = vec![0; homes.len()];
        let mut grain = vec![0; homes.len()];
        let mut crops = vec![0; homes.len()];
        for field in &mut self.history.holdings {
            field.harvest = 0;
            if !field.tended(homes) {
                continue;
            }
            let mut yield_sum = 0.;
            for i in land.patch(field.center, field.half) {
                let soil = land.soil[i];
                let moisture = (soil.moisture * self.rain).min(1.);
                yield_sum += SPACING
                    * SPACING
                    * soil.fertility
                    * (0.43 + moisture)
                    * (1. - soil.flood)
                    * (1. - land.grade[i]);
            }
            field.harvest = (yield_sum * 0.93).round().max(1.) as u16;
            crops[field.tenant] = field.harvest;
            g.harvest += field.harvest;
        }
        for (i, (h, f)) in homes.iter().zip(&self.families).enumerate() {
            if h.residents == 0 {
                g.vacant += 1;
                continue;
            }
            let effort = (6. + f32::from(h.residents.min(4)) + draw(f.key, 27) * 3.).round();
            match h.work {
                Trade::Fish => catches[i] = effort as u16,
                Trade::Grain => grain[i] = (effort * self.rain).round() as u16,
                _ => {}
            }
        }
        g.catch = (self.fish * 4 / 5).min(catches.iter().sum());
        self.fish -= g.catch;
        g.grain = self.resources.grist.min(grain.iter().sum());
        g.flour = g.grain * 4 / 5;
        let available = g.catch + g.harvest + g.flour;
        g.exports = self
            .buyers
            .min(g.catch)
            .min((available + g.carryover).saturating_sub(g.population));
        // Returned cargo purchases durable provisions and construction wood.
        g.imports = g.exports * self.price / 200 + g.arrivals / 3;
        let provision = available + g.imports - g.exports;
        let catches = share(g.catch, &catches);
        let flour = share(g.flour, &grain);
        let merchants = homes
            .iter()
            .filter(|h| h.residents > 0 && h.work == Trade::Market)
            .count()
            .max(1);
        let consignments = (available + g.imports + g.exports) / merchants as u16;
        let mut wages = Vec::with_capacity(homes.len());
        for (i, h) in homes.iter_mut().enumerate() {
            if h.residents == 0 {
                wages.push(0);
                continue;
            }
            let loads = match h.work {
                Trade::Fish => catches[i],
                Trade::Grain => flour[i],
                Trade::Garden => crops[i],
                Trade::Market => consignments.div_ceil(5),
                Trade::Inn => (g.arrivals + g.imports + g.exports).div_ceil(6),
                Trade::Mill => g.flour.div_ceil(5),
            };
            // Longer walks leave fewer working hours. Every inhabited
            // address needs water, even when there are no saleable loads.
            let distance = f32::from(h.work_m);
            h.trips = loads + u16::from(h.residents).div_ceil(2);
            wages.push((loads + 2).saturating_sub((distance / 24.) as u16).max(1));
        }
        let income = share(provision, &wages);
        for (h, earnings) in homes.iter_mut().zip(income) {
            h.income = earnings;
            h.stores += earnings;
            let needs = u16::from(h.residents);
            h.shortfall = needs.saturating_sub(h.stores) as u8;
            g.shortfall += u16::from(h.shortfall);
            h.stores = h.stores.saturating_sub(needs);
            g.stores += h.stores;
        }
    }

    pub fn finish(&mut self, crossings: u32) {
        self.now.crossings = crossings;
        self.history.generations.push(self.now);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn depletion_survives_recruitment_and_lost_income() {
        assert_eq!(replenish(0, 120, 8.), 0);
        assert_eq!(replenish(120, 120, 8.), 120);
        assert!(replenish(12, 120, 8.) < replenish(40, 120, 8.));
        let weights = [6, 0, 7, 1, 5];
        for total in 0..=200 {
            let portions = share(total, &weights);
            assert_eq!(portions[1], 0);
            assert_eq!(portions.iter().sum::<u16>(), total);
        }
    }
}
