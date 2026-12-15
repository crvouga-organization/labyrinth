//! Observers only. No picture, metric or comparison feeds back into growth.
use super::*;
use std::io::Write;

pub(super) const CHANGED_PRICE: u16 = 55;

pub(super) struct Snapshot {
    pub height: Vec<f32>,
    pub wear: Vec<u8>,
    pub lots: Vec<Lot>,
    pub history: History,
}

impl Snapshot {
    pub fn take(land: &Land, streets: &Streets, lots: &[Lot], history: &History) -> Self {
        let mut copy = land.clone();
        let mut lots = lots.to_vec();
        let wear = streets.wear(land);
        copy.finish(&mut lots, &wear);
        Self {
            height: copy.height,
            wear,
            lots,
            history: history.clone(),
        }
    }
}

fn profile(out: &mut fs::File, seed: u64, key: u64, price: u16, plan: &Plan) {
    let s = &plan.early;
    assert_eq!(s.height.len(), CELLS);
    assert_eq!(s.wear.len(), CELLS);
    assert_eq!(s.lots.len(), s.history.households.len());
    let freight: f32 = plan.route.windows(2).map(|w| w[0].dist(w[1])).sum();
    let mut jobs = [0usize; 6];
    for h in &plan.history.households {
        jobs[h.work as usize] += usize::from(h.residents > 0);
    }
    for (j, g) in plan.history.generations.iter().enumerate() {
        writeln!(out, "{seed}\t{key}\t{price}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{freight:.1}\t{jobs:?}",
            j + 1, g.population, g.arrivals, g.births, g.deaths, g.departures, g.catch, g.harvest, g.grain,
            g.flour, g.imports, g.exports, g.carryover, g.stores, g.shortfall, g.built, g.abandoned, g.reused, g.vacant,
            g.crossings, plan.lots.len(), plan.history.holdings.len()).unwrap();
    }
}

/// The gallery reads the actual snapshots, independent of any particular
/// layout of inlet.pack. The unoccupied frame has no structures or tread.
fn maps(dir: &Path, base: &Plan, other: &Plan) {
    fs::create_dir_all(dir).unwrap();
    let land = &base.land;
    let site = land.site;
    let mut raster = Vec::new();
    for i in 0..CELLS {
        let water = land.river[i].unwrap_or(harbor::SEA).max(harbor::SEA);
        raster.extend(land.natural[i].to_le_bytes());
        raster.extend(water.to_le_bytes());
        raster.push((255. * land.soil[i].cover).round() as u8);
        for (h, w) in [
            (&base.early.height, &base.early.wear),
            (&land.height, &base.wear),
            (&other.land.height, &other.wear),
        ] {
            raster.extend(h[i].to_le_bytes());
            raster.push(w[i]);
        }
    }
    fs::write(dir.join("relief.bin"), raster).unwrap();
    let mut out = fs::File::create(dir.join("plots.tsv")).unwrap();
    writeln!(out, "stage\tuse\tx\tz\trx\trz\tdoor_x\tdoor_z\tfounded\tresidents\tvacant_for\twork_x\twork_z\twork_m\tstores\ttrips").unwrap();
    for (stage, lots, history) in [
        ("first", &base.early.lots, &base.early.history),
        ("mature", &base.lots, &base.history),
        ("changed", &other.lots, &other.history),
    ] {
        let mut record = |name: &str, block: Block| {
            let (q, h) = (block.center, block.half);
            writeln!(out, "{stage}\t{name}\t{}\t{}\t{}\t{}", q.x, q.z, h.x, h.z).unwrap();
        };
        record(
            "Pier",
            rect(site.landing - p(0., harbor::PIER_HALF.z), harbor::PIER_HALF),
        );
        // The survey buys the right of way. Construction belongs to the
        // first generation whose work actually takes them to the far bank.
        if history.generations.iter().any(|g| g.crossings != 0) {
            record("Bridge", land.deck);
        }
        for (name, block) in ["Well", "MarketStand", "Light", "Wheel"]
            .into_iter()
            .zip(civic(site, land.deck))
        {
            record(name, block);
        }
        for field in &history.holdings {
            record(
                if field.harvest > 0 { "Field" } else { "Fallow" },
                rect(field.center, field.half),
            );
        }
        for (lot, h) in lots.iter().zip(&history.households) {
            let (q, r, d, w) = (lot.block.center, lot.block.half, lot.door, h.workplace);
            writeln!(
                out,
                "{stage}\t{:?}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}\t{}",
                h.work,
                q.x,
                q.z,
                r.x,
                r.z,
                d.x,
                d.z,
                h.founded,
                h.residents,
                h.vacant_for,
                w.x,
                w.z,
                h.work_m,
                h.stores,
                h.trips
            )
            .unwrap();
        }
    }
}

fn pair(out: &mut fs::File, seed: u64, key: u64, a: &Plan, b: &Plan) {
    assert_eq!(a.land.natural, b.land.natural);
    assert_eq!(a.land.river, b.land.river);
    assert_eq!(a.land.soil, b.land.soil);
    assert_eq!(a.land.site, b.land.site);
    assert_eq!(a.land.deck.top, b.land.deck.top);
    let same = a
        .lots
        .iter()
        .filter(|l| b.lots.iter().any(|r| r.block.center == l.block.center))
        .count();
    let changed = a.wear.iter().zip(&b.wear).filter(|(x, y)| x != y).count();
    let area = a
        .wear
        .iter()
        .zip(&b.wear)
        .filter(|(x, y)| (**x >= 64) != (**y >= 64))
        .count() as f32
        * SPACING
        * SPACING;
    let route = a.route != b.route;
    let o = a.land.site.origin;
    writeln!(
        out,
        "{seed}\t{key}\t{}\t{}\t{same}\t{}\t{}\t{changed}\t{area:.2}\t{route}",
        o.x,
        o.z,
        a.lots.len() - same,
        b.lots.len() - same
    )
    .unwrap();
}

pub(super) fn run(dir: &Path, mut ids: Vec<u64>, histories: bool) {
    fs::create_dir_all(dir).unwrap();
    let mut out = fs::File::create(dir.join("census.tsv")).unwrap();
    writeln!(out, "island\thistory\tprice\tcohort\tpopulation\tarrivals\tbirths\tdeaths\tdepartures\tcatch\tharvest\tgrain\tflour\timports\texports\tcarryover\tstores\tshortfall\tbuilt\tabandoned\treused\tvacant\tcrossings\tfinal_lots\tfinal_fields\tfinal_freight_m\tfinal_firms").unwrap();
    let mut pairs = fs::File::create(dir.join("comparison.tsv")).unwrap();
    writeln!(pairs, "island\thistory\torigin_x\torigin_z\tsame_sites\tlost_sites\tnew_sites\tchanged_wear\tchanged_lane_m2\tchanged_freight").unwrap();
    let on = if histories { Some(ids.remove(0)) } else { None };
    if ids.is_empty() {
        ids.extend(installed());
    }
    let mut rejected = Vec::new();
    for key in ids {
        let seed = on.unwrap_or(key);
        assert!(
            installed().any(|id| id == seed),
            "survey for {seed} is not installed"
        );
        let mut original = None;
        for price in [100, CHANGED_PRICE] {
            let result = std::panic::catch_unwind(|| {
                let p = settle::grow(seed, key, price);
                let checked = std::panic::catch_unwind(|| verify::Batch::default().check(seed, &p));
                (checked.is_ok(), p)
            });
            if let Ok((valid, plan)) = result {
                profile(&mut out, seed, key, price, &plan);
                if price == 100 {
                    original = Some(plan);
                } else if let Some(base) = original.as_ref() {
                    pair(&mut pairs, seed, key, base, &plan);
                    maps(&dir.join(format!("{seed}-{key}")), base, &plan);
                }
                if valid {
                    continue;
                }
            }
            rejected.push((seed, key, price));
        }
    }
    assert!(
        rejected.is_empty(),
        "failed island, history and price {rejected:?}"
    );
}
