//! Little-endian ledgers followed by the walks to work, both in exact
//! catalogue order. A sack feeds one person for the sampled season.
use crate::{P, forward, harbor, inlet, lanes, p};

pub const MAGIC: &[u8; 8] = b"MILLC101";
pub const LIMIT: usize = 32_768;
pub const YEARS: usize = 6;
pub const FAILURE: u8 = 3;
pub const WALKS: &[u8; 8] = b"WALKv001";
pub const STEP_LIMIT: usize = 1024;

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u8)]
pub enum Channel {
    Shop,
    Rover,
    Boat,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u8)]
pub enum Economy {
    Farming,
    Fishing,
    Mixed,
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Berth {
    /// Metres in the game's survey frame. The bow faces along +z.
    pub center: P,
    pub half: P,
    pub top: f32,
    pub yaw: f32,
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Season {
    /// Rain and rough weather indices in percent.
    pub rain: u8,
    pub storm: u8,
    pub carryover: u16,
    pub catch: u16,
    /// Usable crops and flour, excluding seed kept for the next sowing.
    pub harvest: u16,
    /// Cargo that can reach the market before the buyer's credit limit.
    pub capacity: u16,
    pub imports: u16,
    pub exports: u16,
    pub stores: u16,
    pub shortfall: u16,
}

impl Season {
    /// Losing at least one eighth of the season's meals breaks a lease.
    pub fn failed(self, demand: u16) -> bool {
        self.shortfall >= demand.div_ceil(8)
    }
}

#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Ledger {
    /// Population at the last census and one season's household need.
    pub demand: u16,
    pub households: u16,
    pub market_homes: u16,
    pub fishers: u16,
    pub growers: u16,
    /// Freight walk from the quay to the market in metres.
    pub haul_m: u16,
    /// Cargo and orders inherited from past generations, in sacks.
    pub trade: u16,
    pub orders: u16,
    pub opening_stores: u16,
    /// Field condition and exposure of the fishing grounds in percent.
    pub moisture: u8,
    pub fertility: u8,
    pub flood: u8,
    pub exposure: u8,
    pub years: u8,
    pub failures: u8,
    pub seasons: [Season; YEARS],
}

impl Ledger {
    pub fn recent(&self) -> &[Season] {
        &self.seasons[..usize::from(self.years)]
    }
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Port {
    pub channel: Channel,
    /// Last working economy, retained even after departure.
    pub economy: Economy,
    pub abandoned: bool,
    /// Parcels available to the arriving crew and coins per purchase.
    pub provisions: u16,
    pub price: u8,
    /// Seller's feet, customer position and seller's heading in radians.
    pub point: P,
    pub stand: P,
    pub yaw: f32,
    pub hull: Option<Berth>,
    pub ledger: Ledger,
}

/// The table ashore, in metres. Include the valance or the projecting
/// pannier straps when reserving space for people to walk past.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Counter {
    pub center: P,
    pub forward: f32,
    pub height: f32,
    pub half: P,
    facing: P,
}

impl Counter {
    pub fn at(channel: Channel, point: P, stand: P) -> Option<Self> {
        let (forward, height, depth) = match channel {
            Channel::Shop => (0.74, 0.84, 0.228),
            Channel::Rover => (0.65, 0.70, 0.332),
            Channel::Boat => return None,
        };
        let facing = (stand - point).unit();
        Some(Self {
            center: point + facing * forward,
            facing,
            forward,
            height,
            half: p(0.487, depth),
        })
    }

    /// A swept segment and a padded rectangle can separate along either
    /// table axis or the normal to the segment. Keep square corner margins.
    pub fn blocks(self, a: P, b: P, pad: f32) -> bool {
        let right = p(self.facing.z, -self.facing.x);
        let local = |v: P| p(v.dot(right), v.dot(self.facing));
        let mid = local((a + b) * 0.5 - self.center);
        let step = local((b - a) * 0.5);
        let half = self.half + p(pad, pad);
        mid.x.abs() <= half.x + step.x.abs()
            && mid.z.abs() <= half.z + step.z.abs()
            && (mid.x * step.z - mid.z * step.x).abs()
                <= half.x * step.z.abs() + half.z * step.x.abs()
    }
}

impl Port {
    pub fn counter(&self) -> Option<Counter> {
        Counter::at(self.channel, self.point, self.stand)
    }

    pub fn food(&self) -> &'static str {
        if self.abandoned || self.channel == Channel::Boat {
            return "ship's biscuit";
        }
        match self.economy {
            Economy::Farming => "oatcakes",
            Economy::Fishing => "salt fish",
            Economy::Mixed => "fish pie",
        }
    }
}

#[derive(Debug, Default, PartialEq)]
pub struct Duty {
    pub attendant: Option<usize>,
    pub walk: Vec<P>,
}

pub struct Page {
    pub port: Port,
    pub duty: Duty,
}

struct Reader<'a>(&'a [u8]);

impl Reader<'_> {
    fn take<const N: usize>(&mut self) -> [u8; N] {
        let (value, rest) = self.0.split_first_chunk().expect("truncated trading year");
        self.0 = rest;
        *value
    }

    fn byte(&mut self) -> u8 {
        self.take::<1>()[0]
    }

    fn count(&mut self) -> u16 {
        u16::from_le_bytes(self.take())
    }

    fn scalar(&mut self) -> f32 {
        let x = f32::from_le_bytes(self.take());
        assert!(x.is_finite());
        x
    }

    fn point(&mut self) -> P {
        p(self.scalar(), self.scalar())
    }

    fn duty(&mut self, seed: u64, port: &Port) -> Duty {
        assert_eq!(u64::from_le_bytes(self.take()), seed, "wrong counter walk");
        let id = self.byte();
        let steps = usize::from(self.count());
        if port.abandoned || port.channel == Channel::Boat {
            assert_eq!((id, steps), (u8::MAX, 0));
            return Duty::default();
        }
        assert!(usize::from(id) < crate::RESIDENTS && (1..=STEP_LIMIT).contains(&steps));
        let mut walk = Vec::with_capacity(steps + 1);
        let mut q = port.point;
        walk.push(q);
        for _ in 0..steps {
            let (dx, dz) = lanes::DIRECTIONS[usize::from(self.byte())];
            q = q + p(dx as f32, -dz as f32) * lanes::STEP;
            assert!(inlet::inside(q));
            walk.push(q);
        }
        walk.reverse();
        Duty {
            attendant: Some(usize::from(id)),
            walk,
        }
    }

    fn ledger(&mut self) -> Ledger {
        let ledger = Ledger {
            demand: self.count(),
            households: self.count(),
            market_homes: self.count(),
            fishers: self.count(),
            growers: self.count(),
            haul_m: self.count(),
            trade: self.count(),
            orders: self.count(),
            opening_stores: self.count(),
            moisture: self.byte(),
            fertility: self.byte(),
            flood: self.byte(),
            exposure: self.byte(),
            years: self.byte(),
            failures: self.byte(),
            seasons: std::array::from_fn(|_| Season {
                rain: self.byte(),
                storm: self.byte(),
                carryover: self.count(),
                catch: self.count(),
                harvest: self.count(),
                capacity: self.count(),
                imports: self.count(),
                exports: self.count(),
                stores: self.count(),
                shortfall: self.count(),
            }),
        };
        assert!((1..=YEARS as u8).contains(&ledger.years));
        assert!(ledger.demand >= ledger.households && ledger.households > 0);
        assert!(ledger.market_homes <= ledger.households && ledger.haul_m > 0);
        assert!(
            [
                ledger.moisture,
                ledger.fertility,
                ledger.flood,
                ledger.exposure
            ]
            .iter()
            .all(|&v| v <= 100)
        );
        let mut prior = ledger.opening_stores;
        let mut failures = 0;
        for year in ledger.recent() {
            assert!(failures < FAILURE && year.rain <= 100 && year.storm <= 100);
            assert!(year.carryover <= prior && year.imports <= year.capacity);
            assert!(year.exports <= year.catch && year.shortfall <= ledger.demand);
            assert_eq!(
                u32::from(year.carryover)
                    + u32::from(year.catch)
                    + u32::from(year.harvest)
                    + u32::from(year.imports)
                    + u32::from(year.shortfall),
                u32::from(ledger.demand) + u32::from(year.exports) + u32::from(year.stores)
            );
            prior = year.stores;
            failures = if year.failed(ledger.demand) {
                failures + 1
            } else {
                0
            };
        }
        assert_eq!(failures, ledger.failures);
        assert!(failures == FAILURE || usize::from(ledger.years) == YEARS);
        assert!(
            ledger.seasons[usize::from(ledger.years)..]
                .iter()
                .all(|y| *y == Season::default())
        );
        ledger
    }

    fn port(&mut self, seed: u64) -> Port {
        assert_eq!(u64::from_le_bytes(self.take()), seed, "wrong trade page");
        let channel = [Channel::Shop, Channel::Rover, Channel::Boat][self.byte() as usize];
        let economy = [Economy::Farming, Economy::Fishing, Economy::Mixed][self.byte() as usize];
        let provisions = self.count();
        let price = self.byte();
        let point = self.point();
        let stand = self.point();
        let yaw = self.scalar();
        let berth = Berth {
            center: self.point(),
            half: self.point(),
            top: self.scalar(),
            yaw: self.scalar(),
        };
        let ledger = self.ledger();
        let abandoned = ledger.failures == FAILURE;
        let hull = (channel == Channel::Boat).then_some(berth);
        assert!(channel != Channel::Shop || !abandoned && ledger.market_homes > 0);
        assert!(provisions >= crate::MAX as u16 && (1..=5).contains(&price));
        assert!(inlet::inside(point) && inlet::inside(stand));
        assert!(
            point.dist(stand) < harbor::REACH && forward(yaw).dot((stand - point).unit()) > 0.99
        );
        if let Some(b) = hull {
            let offset = point - b.center;
            assert!(b.top > harbor::SEA && b.top <= harbor::DECK && b.yaw == 0.);
            assert!(offset.x.abs() < b.half.x && offset.z.abs() < b.half.z);
        }
        Port {
            channel,
            economy,
            abandoned,
            provisions,
            price,
            point,
            stand,
            yaw,
            hull,
            ledger,
        }
    }
}

pub fn pages(data: &[u8], seeds: &[u64]) -> Vec<Page> {
    let mut reader = Reader(data);
    let mut pages: Vec<_> = seeds
        .iter()
        .map(|&seed| Page {
            port: reader.port(seed),
            duty: Duty::default(),
        })
        .collect();
    // The original MILLC101 banks predate the walk survey. They can
    // still supply the fixed ledgers during a release transition.
    if !reader.0.is_empty() {
        assert_eq!(&reader.take::<8>(), WALKS);
        for (&seed, page) in seeds.iter().zip(&mut pages) {
            page.duty = reader.duty(seed, &page.port);
        }
    }
    assert!(reader.0.is_empty(), "unexpected trade pages");
    pages
}

pub fn read(data: &[u8], seeds: &[u64]) -> Vec<Port> {
    pages(data, seeds)
        .into_iter()
        .map(|page| page.port)
        .collect()
}
