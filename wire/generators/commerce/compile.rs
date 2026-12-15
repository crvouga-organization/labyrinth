//! The last trading years inherit the eight censuses and the measured
//! freight routes. The port's position and the terrain never move here.
mod access;
mod frontage;
mod market;
mod route;

use access::Access;
use wire::{
    commerce::{Channel, Port, format},
    terrain::town,
    worlds,
};

fn compile(seed: u64, access: &Access, import_limit: u16) -> Port {
    let history = town::history(seed).expect("commerce requires the town ledger");
    let opening = market::inherit(seed, history, access.haul_m);
    let census = *history.generations.last().unwrap();
    let ledger = market::settle(
        seed,
        &wire::biome::island(seed).climate,
        census,
        opening,
        import_limit,
    );
    let berth = access.boat();
    let (channel, provisions, price) = market::outlet(&ledger, berth.is_some());
    let counter = match channel {
        Channel::Boat => berth.unwrap(),
        other => access.land(other),
    };
    assert!(
        access.reachable(&counter),
        "island {seed} has no point of sale"
    );
    Port {
        channel,
        economy: market::economy(&ledger),
        abandoned: ledger.failures == format::FAILURE,
        provisions,
        price,
        point: counter.point,
        stand: counter.stand,
        yaw: (counter.stand - counter.point).yaw(),
        hull: counter.hull,
        ledger,
    }
}

fn encode(seed: u64, port: &Port, out: &mut Vec<u8>) {
    out.extend(seed.to_le_bytes());
    out.extend([port.channel as u8, port.economy as u8]);
    out.extend(port.provisions.to_le_bytes());
    out.push(port.price);
    out.extend(
        [
            port.point.x,
            port.point.z,
            port.stand.x,
            port.stand.z,
            port.yaw,
        ]
        .into_iter()
        .flat_map(f32::to_le_bytes),
    );
    if let Some(b) = port.hull {
        out.extend(
            [b.center.x, b.center.z, b.half.x, b.half.z, b.top, b.yaw]
                .into_iter()
                .flat_map(f32::to_le_bytes),
        );
    } else {
        out.extend([0; 24]);
    }
    let l = &port.ledger;
    out.extend(
        [
            l.demand,
            l.households,
            l.market_homes,
            l.fishers,
            l.growers,
            l.haul_m,
            l.trade,
            l.orders,
            l.opening_stores,
        ]
        .into_iter()
        .flat_map(u16::to_le_bytes),
    );
    out.extend([
        l.moisture,
        l.fertility,
        l.flood,
        l.exposure,
        l.years,
        l.failures,
    ]);
    for y in &l.seasons {
        out.extend([y.rain, y.storm]);
        out.extend(
            [
                y.carryover,
                y.catch,
                y.harvest,
                y.capacity,
                y.imports,
                y.exports,
                y.stores,
                y.shortfall,
            ]
            .into_iter()
            .flat_map(u16::to_le_bytes),
        );
    }
}

pub fn bake() -> Vec<u8> {
    let mut out = format::MAGIC.to_vec();
    let mut economies = [0; 3];
    let mut channels = [0; 3];
    let mut departed = 0;
    let mut duties = Vec::new();
    let mut walks = format::WALKS.to_vec();
    let mut longest = (0., 0);
    for &seed in worlds::installed() {
        let access = Access::survey(seed);
        let port = compile(seed, &access, u16::MAX);
        let offset = out.len();
        encode(seed, &port, &mut out);
        assert_eq!(format::read(&out[offset..], &[seed]), [port]);
        let duty = route::assign(&access, &port);
        route::encode(seed, &duty, &mut walks);
        let metres: f32 = duty.walk.windows(2).map(|edge| edge[0].dist(edge[1])).sum();
        if metres > longest.0 {
            longest = (metres, seed);
        }
        duties.push(duty);
        economies[port.economy as usize] += 1;
        channels[port.channel as usize] += 1;
        departed += usize::from(port.abandoned);
        let l = &port.ledger;
        let last = l.recent().last().unwrap();
        println!(
            "trade seed={seed} {:?} {:?} departed={} years={} mouths={} haul_m={} exposure={} \
             catch={} harvest={} imports={} unmet={} stores={} parcels={} price={}",
            port.economy,
            port.channel,
            port.abandoned,
            l.years,
            l.demand,
            l.haul_m,
            l.exposure,
            last.catch,
            last.harvest,
            last.imports,
            last.shortfall,
            last.stores,
            port.provisions,
            port.price,
        );
    }
    out.extend(walks);
    let pages = format::pages(&out[8..], worlds::installed());
    let residents = duties.iter().filter(|d| d.attendant.is_some()).count();
    for (page, duty) in pages.iter().zip(duties) {
        assert_eq!(page.duty, duty);
    }
    println!("resident counters={residents} longest walk (metres, island)={longest:?}");
    out.extend(blake3::hash(&out).as_bytes());
    assert!(out.len() <= format::LIMIT);
    println!(
        "commerce bytes={} farming/fishing/mixed={economies:?} shop/rover/boat={channels:?} departed={departed}",
        out.len()
    );
    out
}

#[cfg(test)]
mod tests;
