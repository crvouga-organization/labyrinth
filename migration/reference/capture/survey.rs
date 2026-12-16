//! Independent observations from the merged game's public survey APIs.
use super::{BASE, Path, fs, json, write};
use wire::{
    Block, P, biome, commerce, grove, harbor, haven, husbandry, inlet, p, region, terrain::town,
    tracks, valley, worlds,
};

fn point(out: &mut Vec<u8>, q: P) {
    out.extend(q.x.to_le_bytes());
    out.extend(q.z.to_le_bytes());
}

fn block(out: &mut Vec<u8>, b: &Block) {
    point(out, b.center);
    point(out, b.half);
    out.extend(b.top.to_le_bytes());
}

pub(super) fn record(root: &Path) {
    let mut islands = Vec::new();
    let rules = domain::Rules::load();
    for &seed in worlds::installed() {
        let save = |name, bytes| fs::write(root.join(format!("{seed}-{name}.bin")), bytes).unwrap();
        let mut natural = Vec::new();
        let mut occupied = Vec::new();
        let mut land = 0;
        for z in -288..=288 {
            for x in -288..=288 {
                let at = p(x as f32, z as f32) * 2.;
                let y = inlet::height(seed, at).unwrap();
                natural.extend(y.to_le_bytes());
                land += i32::from(y > harbor::SEA);
                // Exclude the fine court's transcendental model from a bitwise
                // platform comparison. Sample its footings below in metres.
                if !region::works(at.x, at.z) {
                    occupied.extend(region::height(seed, at.x, at.z).to_le_bytes());
                }
            }
        }
        save("natural", natural);
        save("occupied", occupied);
        let mut trees = Vec::new();
        for z in grove::Z {
            for x in grove::X {
                for tree in grove::trees(seed, (x, z)) {
                    point(&mut trees, tree.pos);
                    trees.extend(tree.height.to_le_bytes());
                    trees.extend(tree.seed.to_le_bytes());
                }
            }
        }
        let stems = trees.len() / 20;
        save("trees", trees);
        let frame = inlet::frame(seed);
        let site = inlet::site(seed);
        let ledger = commerce::site(seed);
        let farm = husbandry::site(seed);
        let drive = wire::port::current::drive(seed);
        let mut settlement = Vec::new();
        point(&mut settlement, drive.center);
        for f in [
            drive.axle,
            drive.radius,
            drive.half_span,
            drive.flow.x,
            drive.flow.z,
            drive.radians_per_second,
            drive.entry,
            drive.exit,
            drive.start,
        ] {
            settlement.extend(f.to_le_bytes());
        }
        settlement.extend((drive.paddles as u32).to_le_bytes());
        point(&mut settlement, farm.town);
        for q in farm.graze {
            point(&mut settlement, q);
        }
        let streets = wire::lanes::streets(seed);
        for id in 0..wire::RESIDENTS {
            let h = wire::lanes::dwelling(seed, id);
            let family = streets.household(id).unwrap();
            settlement.push(h.plot as u8);
            for p in [h.approach, h.door, h.outward, h.bed] {
                point(&mut settlement, p);
            }
            settlement.extend(h.sill.to_le_bytes());
            settlement.extend(h.floor.to_le_bytes());
            settlement.push(family.work as u8);
            point(&mut settlement, family.workplace);
            settlement.extend([family.founded, family.residents]);
            settlement.extend(family.work_m.to_le_bytes());
            settlement.extend(family.income.to_le_bytes());
            settlement.push(family.shortfall);
            settlement.extend(family.stores.to_le_bytes());
            settlement.extend(family.trips.to_le_bytes());
        }
        let local = commerce::attendant(seed).map_or(-1, |id| id as i32);
        settlement.extend(local.to_le_bytes());
        let walk = commerce::to_counter(seed);
        settlement.extend((walk.len() as u16).to_le_bytes());
        for &q in walk {
            point(&mut settlement, q);
        }
        save("settlement", settlement);
        let road = tracks::road(seed);
        let route = town::route(seed);
        assert_eq!(route.last(), road.first());
        let layout = domain::layout(seed, rules);
        let lock = valley::lock::site(seed);
        let mut geom = Vec::new();
        for q in [
            frame.origin,
            frame.north,
            site.origin,
            site.landing,
            site.beacon,
            site.wheel,
            site.well,
            site.market,
            site.exit,
            ledger.stand,
            ledger.point,
            farm.gate,
            farm.rows[0],
            farm.rows[1],
            farm.rows[2],
            farm.pasture,
            farm.shelter,
            farm.drink,
            farm.water,
            farm.outward,
            valley::gates(seed)[0].center,
            lock.gate.center,
            lock.shortcut.center,
            lock.plate,
            lock.ballast,
            layout.plate,
            layout.barrel,
            layout.food,
            layout.pen,
            layout.den,
            layout.latch,
            layout.prize,
        ] {
            point(&mut geom, q);
        }
        block(&mut geom, &town::bridge(seed));
        for (i, b) in town::plots(seed).iter().enumerate() {
            block(&mut geom, b);
            point(&mut geom, town::door(seed, i));
            geom.push(town::trade(seed, i) as u8);
        }
        for b in valley::walls(seed).iter().chain(&layout.blocks[..17]) {
            block(&mut geom, b);
        }
        for &q in route.iter().chain(&road[1..]) {
            point(&mut geom, q);
        }
        save("geometry", geom);
        let climate = biome::island(seed).climate;
        let season = climate.season(0.);
        let pond = haven::site(seed);
        let (a, b) = farm.segments().next().unwrap();
        let samples = [
            site.landing,
            site.wheel,
            site.bridge,
            site.market,
            farm.water,
            pond.pond,
            (a + b) * 0.5 + p(0.17, -0.1),
            road[road.len() / 2] + p(0.25, 0.08),
            road[road.len() - 1],
            lock.plate,
            p(-11.825, -17.34),
            p(0.23, 16.5),
            layout.plate,
            layout.prize,
            p(337.54, -117.48),
        ]
        .map(|q| {
            let y = region::height(seed, q.x, q.z);
            let mut water = inlet::water(seed, q)
                .unwrap_or(harbor::SEA)
                .max(harbor::SEA);
            if let Some(level) = pond.pond_stage(q).filter(|&level| level > y) {
                water = water.max(level);
            }
            let flow = inlet::flow(seed, q).unwrap_or(p(0., 0.));
            let soil = inlet::soil(seed, q);
            let wear = town::wear(seed, q)
                .max(tracks::wear(seed, q))
                .max(farm.wear(q));
            [
                q.x,
                q.z,
                y,
                water,
                soil.moisture,
                soil.fertility,
                soil.flood,
                soil.cover,
                wear,
                flow.x,
                flow.z,
            ]
        });
        islands.push(json!({
            "seed": seed.to_string(), "land": land, "stems": stems,
            "next": ([0, 1, u64::MAX].map(|run| worlds::next(seed, run).to_string())),
            "plots": town::plots(seed).len(), "walls": valley::walls(seed).len() + 17,
            "road": route.len() + road.len() - 1, "farmer": farm.farmer,
            "trade": [ledger.channel as u16, ledger.provisions, ledger.price as u16, ledger.abandoned as u16],
            "wheel": ([0_f32, 3.25, 180.].map(|t| [t, drive.angle(t), drive.phase(t), drive.lift_phase(t)])),
            "climate": [season.rain_mm, climate.latitude_deg.to_radians(), season.daylight_h,
                        season.humidity, season.celsius],
            "samples": samples,
        }));
    }
    write(
        root,
        "survey-v1.json",
        json!({"base": BASE, "schema": 1, "islands": islands}),
    );
}
