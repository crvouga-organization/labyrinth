//! A representative lean season in each of the six years since the last
//! census. Climate spells persist across harvests. Rain and offshore
//! weather have separate streams and never read the inhabitants' ancestry.
use wire::{
    biome,
    commerce::{Channel, Economy, Ledger, Season, YEARS, format::FAILURE},
    forward, harbor, inlet, stream,
    terrain::town::{Generation, History, Trade},
};

/// Mean distance travelled by a wave before meeting a shoal, expressed
/// as a percentage of a 50 m fetch around the surveyed mooring.
fn exposure(seed: u64) -> u8 {
    let origin = harbor::berth(seed);
    let mut open = 0;
    for bearing in 0..16 {
        let ray = forward(std::f32::consts::TAU * bearing as f32 / 16.);
        for step in 1..=25 {
            let at = origin + ray * (2. * step as f32);
            if !inlet::height(seed, at).is_some_and(|bed| harbor::SEA - bed >= 0.30) {
                break;
            }
            open += 1;
        }
    }
    ((open + 2) / 4) as u8
}

/// Weight the local climate by the output of parcels still in use.
/// One quarter of the sample represents the wider growing region that
/// also supplies the mill. Empty fields leave only the island census.
fn soil(seed: u64, history: &History) -> [u8; 3] {
    let island = biome::island(seed);
    let mut plot = [0.; 3];
    let mut output = 0.;
    for field in history.holdings.iter().filter(|f| f.harvest > 0) {
        let ground = inlet::soil(seed, field.center);
        let share = f32::from(field.harvest);
        output += share;
        for (total, value) in plot
            .iter_mut()
            .zip([ground.moisture, ground.fertility, ground.flood])
        {
            *total += share * value;
        }
    }
    let region = [island.moisture, island.fertility, island.flood];
    std::array::from_fn(|i| {
        let local = if output > 0. {
            plot[i] / output
        } else {
            region[i]
        };
        ((3. * local + region[i]) * 25.).round() as u8
    })
}

pub(super) fn inherit(seed: u64, history: &History, haul_m: u16) -> Ledger {
    let census = history.generations.last().unwrap();
    let [moisture, fertility, flood] = soil(seed, history);
    let mut ledger = Ledger {
        demand: census.population,
        haul_m,
        opening_stores: census.stores,
        moisture,
        fertility,
        flood,
        exposure: exposure(seed),
        ..Ledger::default()
    };
    for house in history.households.iter().filter(|h| h.residents > 0) {
        ledger.households += 1;
        let workers = u16::from(house.adults());
        match house.work {
            Trade::Fish => ledger.fishers += workers,
            Trade::Garden | Trade::Grain | Trade::Mill => ledger.growers += workers,
            Trade::Market => ledger.market_homes += 1,
            Trade::Inn => {}
        }
    }
    // Half the old shipping relationships persist through succession.
    for generation in &history.generations {
        ledger.trade = (ledger.trade + generation.imports).div_ceil(2);
        ledger.orders = (ledger.orders + generation.exports).div_ceil(2);
    }
    ledger
}

fn weather(seed: u64, tag: u64, year: u64) -> u8 {
    let spell = stream(seed, tag + year / 3) % 101;
    let anomaly = stream(seed, tag + 16 + year) % 101;
    ((2 * spell + anomaly) / 3) as u8
}

// Cargo loses one handling interval per 100 m of loaded travel. Preserve
// the same cost when comparing the overhead of a permanent storefront.
const HANDLING_M: u32 = 100;

pub(super) fn settle(
    seed: u64,
    climate: &biome::Climate,
    census: Generation,
    mut ledger: Ledger,
    import_limit: u16,
) -> Ledger {
    // The lean season spans two dry months and one ordinary month.
    // Approximate crop water demand in mm/month. The census stores the
    // underlying readings so a dry spell need not imply poor soil.
    let rain_mm = (2. * climate.dry_month_mm + climate.rain_mm / 12.) / 3.;
    let need_mm = 50. + 2. * climate.mean_c.max(0.);
    let cloud = (100. * climate.cloud).round() as u16;
    let mut reserves = ledger.opening_stores;
    let mut credit = 2 * ledger.trade;
    for i in 0..YEARS {
        // Years range from half to one and a half times normal rain.
        // Index 50 replenishes root-zone losses exactly. Cloud cover is
        // a proxy for maritime weather, independent of the rain anomaly.
        let anomaly = weather(seed, 0x7261_696e, i as u64);
        let rain = (rain_mm * (50. + f32::from(anomaly)) / need_mm - 50.)
            .round()
            .clamp(0., 100.) as u8;
        let rough = weather(seed, 0x7365_6173, i as u64);
        let storm = ((2 * u16::from(rough) + cloud) / 3) as u8;
        let sailing = 100 - u32::from(storm) * u32::from(ledger.exposure) / 100;
        let water = (u32::from(ledger.moisture) + u32::from(rain))
            .saturating_sub(50)
            .min(100);
        let yield_pct = (40 + water / 2 + u32::from(ledger.fertility) / 5)
            .saturating_sub(u32::from(ledger.flood));
        // One fifth goes to seed and handling losses. Damp and vermin
        // cost a third of what was put away the previous season.
        let catch = (u32::from(census.catch) * sailing * 4 / 500) as u16;
        let harvest = (u32::from(census.harvest + census.flour) * yield_pct * 4 / 500) as u16;
        let carryover = reserves * 2 / 3;
        let supply = carryover + catch + harvest;
        let capacity = ((u32::from(ledger.trade) * sailing
            / (HANDLING_M + u32::from(ledger.haul_m))) as u16)
            .min(import_limit);
        let imports = ledger
            .demand
            .saturating_sub(supply)
            .min(capacity)
            .min(credit);
        let shortfall = ledger.demand.saturating_sub(supply + imports);
        let surplus = supply.saturating_sub(ledger.demand);
        // Feed the households first, then keep a quarter season in reserve
        // before selling spare fish. Two exports buy a sack on the return.
        let exports = surplus
            .saturating_sub(ledger.demand / 4)
            .min(catch)
            .min((u32::from(ledger.orders) * sailing / 100) as u16);
        credit = credit - imports + exports / 2;
        reserves = surplus - exports;
        let year = Season {
            rain,
            storm,
            carryover,
            catch,
            harvest,
            capacity,
            imports,
            exports,
            stores: reserves,
            shortfall,
        };
        ledger.seasons[i] = year;
        ledger.years += 1;
        ledger.failures = if year.failed(ledger.demand) {
            ledger.failures + 1
        } else {
            0
        };
        if ledger.failures == FAILURE {
            break;
        }
    }
    ledger
}

pub(super) fn economy(ledger: &Ledger) -> Economy {
    let catch: u32 = ledger.recent().iter().map(|y| u32::from(y.catch)).sum();
    let crops: u32 = ledger.recent().iter().map(|y| u32::from(y.harvest)).sum();
    // Product and the working population must agree on a specialisation.
    if catch > crops && ledger.fishers > ledger.growers {
        Economy::Fishing
    } else if crops > catch && ledger.growers > ledger.fishers {
        Economy::Farming
    } else {
        Economy::Mixed
    }
}

pub(super) fn outlet(ledger: &Ledger, berth: bool) -> (Channel, u16, u8) {
    let mut imports = 0;
    let mut exports = 0;
    let mut stock = 0;
    for year in ledger.recent() {
        imports += u32::from(year.imports);
        exports += u32::from(year.exports);
        stock += u32::from(year.stores);
    }
    let margin = (stock + exports) / u32::from(ledger.years);
    let sellers = u32::from(ledger.market_homes);
    let haul = u32::from(ledger.haul_m);
    let customers = u32::from(ledger.demand).div_ceil(sellers.max(1));
    let abandoned = ledger.failures == FAILURE;
    let viable =
        !abandoned && sellers > 0 && margin * HANDLING_M >= customers * (HANDLING_M + haul);
    let channel = if viable {
        Channel::Shop
    } else if berth && (abandoned || imports > exports || 2 * haul >= HANDLING_M) {
        Channel::Boat
    } else {
        Channel::Rover
    };
    // A ship's emergency case serves one party even at an empty port.
    // The remainder comes from local sellers or a visitor's own freight.
    // Expedition parcels are a retail allotment separate from census sacks.
    let party = wire::MAX as u32;
    let extra = match channel {
        Channel::Shop => margin / sellers,
        Channel::Rover => u32::from(ledger.trade) / 4,
        Channel::Boat => u32::from(ledger.trade) / 2,
    };
    let provisions = party + extra.min(4 * party);
    let price = (4 * party).div_ceil(provisions) + u32::from(!viable);
    (channel, provisions as u16, price as u8)
}
