//! MILLt002 is a fixed directory of independent settlements. World metres,
//! little-endian, then a BLAKE3 checksum of the header and all pages.
use super::SPACING;
use crate::{Block, P, inlet::Site, p, valley};

pub const MAGIC: &[u8; 8] = b"MILLt002";
pub use crate::inlet::HALF;
pub const WIDTH: usize = (2. * HALF.x / SPACING) as usize + 1;
pub const ROWS: usize = (2. * HALF.z / SPACING) as usize + 1;
pub const CELLS: usize = WIDTH * ROWS;
// Distinct active addresses, not a predetermined number of roofs. The
// compiler also checks the census, services and travel at these addresses.
pub const MIN: usize = crate::RESIDENTS;
pub const MAX: usize = 38;
pub const WAYPOINTS: usize = 384;
pub const HEADER: usize = 8 + 6 * 4 + 1 + 2; // page, two stands, half span, deck, counts
pub const RECORD: usize = 7 * 4 + 1; // Block, door, trade
pub const PAGE: usize = HEADER + MAX * RECORD + WAYPOINTS * 8 + CELLS * 5;
pub const BYTES: usize = 8 + valley::PAGES * PAGE + 32;

/// Original use of the property. No current resident or activity is implied.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
#[repr(u8)]
pub enum Trade {
    Mill,
    Inn,
    Fish,
    Market,
    Garden,
    Grain,
}

impl Trade {
    pub const ALL: [Self; 6] = [
        Self::Mill,
        Self::Inn,
        Self::Fish,
        Self::Market,
        Self::Garden,
        Self::Grain,
    ];
}

/// Optional extension in the zero padding after the last route point. All
/// earlier MILLt002 readers skip those bytes. Old pages have no ledger.
pub const LEDGER: &[u8; 4] = b"LOG1";

/// Census at the end of one generation. Food is measured in standard sacks
/// (one person's provisions for one trading season). Movements are people,
/// property changes count addresses and crossings count loaded or foot trips.
#[derive(Clone, Copy, Debug, Default, PartialEq, Eq)]
pub struct Generation {
    pub population: u16,
    pub arrivals: u16,
    pub births: u16,
    pub deaths: u16,
    pub departures: u16,
    pub catch: u16,
    pub harvest: u16,
    pub grain: u16,
    pub flour: u16,
    pub imports: u16,
    pub exports: u16,
    /// Provisions left after spoilage and departing families.
    pub carryover: u16,
    pub stores: u16,
    pub shortfall: u16,
    pub crossings: u32,
    pub built: u8,
    pub abandoned: u8,
    pub reused: u8,
    pub vacant: u8,
}

/// Last occupants of a standing building. The founding use stays in the
/// plot record. A vacant building has no residents, provisions or journeys.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Household {
    /// One-based generation in which this address was built.
    pub founded: u8,
    pub residents: u8,
    /// Zero while occupied, one in the first census after departure.
    pub vacant_for: u8,
    pub work: Trade,
    pub workplace: P,
    /// Metres to work following the inherited walk, rounded to the nearest metre.
    pub work_m: u16,
    /// Last season's earnings and unmet need in provision sacks.
    pub income: u16,
    pub shortfall: u8,
    pub stores: u16,
    pub trips: u16,
}

pub const COHORT_YEARS: u16 = 20;

impl Household {
    /// A working pair, plus a second pair when the younger generation can
    /// set up independently. Remaining residents are dependants.
    pub fn adults(&self) -> u8 {
        self.residents.min(2) + self.residents.saturating_sub(4).min(2)
    }
}

/// A cultivated or fallow parcel in world metres, with its last tenant.
#[derive(Clone, Copy, Debug, PartialEq)]
pub struct Holding {
    pub tenant: usize,
    pub center: P,
    pub half: P,
    pub gate: P,
    pub harvest: u16,
}

impl Holding {
    pub fn tended(&self, households: &[Household]) -> bool {
        let h = households[self.tenant];
        h.residents > 0 && h.work == Trade::Garden && h.workplace == self.gate
    }
}

/// Initial conditions only. Inventory, employment and errands in a running
/// expedition belong to live residents, never to this immutable record.
#[derive(Clone, Debug, Default, PartialEq)]
pub struct History {
    pub generations: Vec<Generation>,
    pub households: Vec<Household>,
    pub holdings: Vec<Holding>,
}

struct Ledger<'a>(&'a [u8]);

impl Ledger<'_> {
    fn take<const N: usize>(&mut self) -> [u8; N] {
        let (value, rest) = self
            .0
            .split_first_chunk()
            .expect("truncated settlement history");
        self.0 = rest;
        *value
    }

    fn byte(&mut self) -> u8 {
        self.take::<1>()[0]
    }

    fn count(&mut self) -> u16 {
        u16::from_le_bytes(self.take())
    }

    fn point(&mut self) -> P {
        p(
            f32::from_le_bytes(self.take()),
            f32::from_le_bytes(self.take()),
        )
    }
}

impl History {
    /// Read the unused end of the waypoint array once per selected world.
    #[doc(hidden)]
    pub fn read(tail: &[u8], lots: usize, grid: Grid) -> Option<Self> {
        if tail.iter().all(|b| *b == 0) {
            return None;
        }
        let mut data = Ledger(tail.strip_prefix(LEDGER).expect("unknown town history"));
        let generations = data.byte();
        let fields = data.byte();
        assert!(generations > 0 && fields as usize <= lots);
        let mut result = Self::default();
        let mut population = 0u32;
        let mut built = 0usize;
        let mut vacant = 0u16;
        for _ in 0..generations {
            let g = Generation {
                population: data.count(),
                arrivals: data.count(),
                births: data.count(),
                deaths: data.count(),
                departures: data.count(),
                catch: data.count(),
                harvest: data.count(),
                grain: data.count(),
                flour: data.count(),
                imports: data.count(),
                exports: data.count(),
                carryover: data.count(),
                stores: data.count(),
                shortfall: data.count(),
                crossings: u32::from_le_bytes(data.take()),
                built: data.byte(),
                abandoned: data.byte(),
                reused: data.byte(),
                vacant: data.byte(),
            };
            assert_eq!(
                population + u32::from(g.arrivals) + u32::from(g.births),
                u32::from(g.population) + u32::from(g.deaths) + u32::from(g.departures)
            );
            assert_eq!(
                vacant + u16::from(g.abandoned),
                u16::from(g.vacant) + u16::from(g.reused)
            );
            assert_eq!(
                g.carryover + g.catch + g.harvest + g.flour + g.imports + g.shortfall,
                g.population + g.exports + g.stores
            );
            population = u32::from(g.population);
            vacant = u16::from(g.vacant);
            built += g.built as usize;
            result.generations.push(g);
        }
        assert_eq!(built, lots);
        for _ in 0..lots {
            let home = Household {
                founded: data.byte(),
                residents: data.byte(),
                vacant_for: data.byte(),
                work: Trade::ALL[data.byte() as usize],
                workplace: data.point(),
                work_m: data.count(),
                income: data.count(),
                shortfall: data.byte(),
                stores: data.count(),
                trips: data.count(),
            };
            assert!((1..=generations).contains(&home.founded) && grid.contains(home.workplace));
            assert_eq!(home.vacant_for > 0, home.residents == 0);
            assert!(home.vacant_for <= generations - home.founded);
            assert!(home.residents != 0 || home.trips == 0 && home.stores == 0 && home.income == 0);
            assert!(home.shortfall <= home.residents && (home.shortfall == 0 || home.stores == 0));
            result.households.push(home);
        }
        assert_eq!(
            result
                .households
                .iter()
                .map(|h| u32::from(h.residents))
                .sum::<u32>(),
            population
        );
        assert_eq!(
            result
                .households
                .iter()
                .filter(|h| h.residents == 0)
                .count(),
            vacant as usize
        );
        let end = result.generations.last().unwrap();
        assert_eq!(
            result.households.iter().map(|h| h.stores).sum::<u16>(),
            end.stores
        );
        assert_eq!(
            result
                .households
                .iter()
                .map(|h| u16::from(h.shortfall))
                .sum::<u16>(),
            end.shortfall
        );
        assert_eq!(
            result.households.iter().map(|h| h.income).sum::<u16>() + end.exports,
            end.catch + end.harvest + end.flour + end.imports
        );
        for _ in 0..fields {
            let field = Holding {
                tenant: data.byte() as usize,
                center: data.point(),
                half: data.point(),
                gate: data.point(),
                harvest: data.count(),
            };
            assert!(field.tenant < lots && field.half.x > 0. && field.half.z > 0.);
            assert!(
                grid.contains(field.center - field.half)
                    && grid.contains(field.center + field.half)
            );
            assert!(grid.contains(field.gate));
            assert_eq!(field.harvest > 0, field.tended(&result.households));
            result.holdings.push(field);
        }
        assert!(
            data.0.iter().all(|b| *b == 0),
            "trailing settlement history"
        );
        Some(result)
    }
}

pub const WELL_HALF: P = p(0.94, 0.94);
pub const MARKET_HALF: P = p(1.2, 1.5);
pub const LIGHT_HALF: P = p(2.2, 2.2);
pub const WHEEL_HALF: P = p(0.95, 2.2);
pub const DECK_HALF: f32 = 1.65;

/// Horizontal occupied span between the mill wall and the wheel. The live
/// port supplies the measured axle height. Planning needs only the footprint.
pub fn shaft_block(site: Site, axle: f32) -> Block {
    let wall = (site.wheel + crate::inlet::MILL_OFFSET).x + crate::inlet::MILL_HALF.x;
    let end = site.wheel.x - WHEEL_HALF.x;
    let radius = 0.24;
    Block {
        center: p((wall + end) * 0.5, site.wheel.z),
        half: p((end - wall) * 0.5, radius),
        top: axle + radius,
    }
}

/// Contiguous walkable floor over the river. The earth below stays separate.
pub fn bridge_block(site: Site, half_span: f32, top: f32) -> Block {
    Block {
        center: site.bridge,
        half: if site.across.x != 0. {
            p(half_span, DECK_HALF)
        } else {
            p(DECK_HALF, half_span)
        },
        top,
    }
}

pub fn rail_blocks(deck: Block) -> [Block; 2] {
    let (side, half) = if deck.half.x > deck.half.z {
        (p(0., 1.50), p(deck.half.x, 0.08))
    } else {
        (p(1.50, 0.), p(0.08, deck.half.z))
    };
    [-1., 1.].map(|sign| Block {
        center: deck.center + side * sign,
        half,
        top: deck.top + 1.05,
    })
}

/// The origin lies on the inlet's 2 m lattice. The finer triangles split
/// along exactly the same lower-left to upper-right diagonal.
#[derive(Clone, Copy)]
pub struct Grid(pub P);

impl Grid {
    pub fn contains(self, at: P) -> bool {
        let d = at - self.0;
        d.x.abs() <= HALF.x && d.z.abs() <= HALF.z
    }

    pub fn point(self, i: usize) -> P {
        self.0 - HALF + p((i % WIDTH) as f32, (i / WIDTH) as f32) * SPACING
    }

    pub fn sample(self, at: P, read: impl Fn(usize) -> f32) -> f32 {
        let min = self.0 - HALF;
        super::interpolate(at.x, at.z, SPACING, |x, z| {
            // The outermost neighbour has zero weight on the north and east edges.
            let i = ((x - min.x) / SPACING) as usize;
            let j = ((z - min.z) / SPACING) as usize;
            read(j.min(ROWS - 1) * WIDTH + i.min(WIDTH - 1))
        })
    }
}
