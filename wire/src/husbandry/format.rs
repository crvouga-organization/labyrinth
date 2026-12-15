//! A sparse, half-metre walking field. Each site contains its eight
//! destinations, a local connectivity mask and four bytes of directions
//! per accessible cell. Signed coordinates survive island and town shifts.
use super::{Farm, Tread};
use crate::{P, RESIDENTS, inlet, lanes, p};

pub const MAGIC: &[u8; 8] = b"MILLh004";
pub const LIMIT: usize = 3_000_000;
pub const GOALS: usize = 8;
pub const STEP: f32 = lanes::STEP;

pub fn key(q: P) -> [i16; 2] {
    [(q.z / STEP).round() as i16, (q.x / STEP).round() as i16]
}

#[derive(Clone, Copy)]
pub struct Cell {
    pub key: [i16; 2],
    pub exits: u8,
    pub headings: [u8; GOALS / 2],
}

impl Cell {
    pub fn at(self) -> P {
        p(self.key[1] as f32, self.key[0] as f32) * STEP
    }

    pub fn dir(self, goal: usize) -> u8 {
        (self.headings[goal / 2] >> (4 * (goal % 2))) & 15
    }
}

fn take<const N: usize>(data: &mut &[u8]) -> [u8; N] {
    let (part, tail) = data.split_first_chunk().expect("short rural survey");
    *data = tail;
    *part
}

pub fn read(seed: u64, data: &mut &[u8]) -> Farm {
    assert_eq!(u64::from_le_bytes(take(data)), seed, "wrong farm page");
    let farmer = take::<1>(data)[0] as usize;
    assert!(farmer < RESIDENTS);
    let crop_side = match take::<1>(data)[0] {
        0 => -1.,
        1 => 1.,
        _ => panic!("invalid working side"),
    };
    let float = |data: &mut &[u8]| f32::from_le_bytes(take(data));
    let mut point = || {
        let q = p(float(data), float(data));
        assert!(inlet::inside(q), "farm outside survey");
        q
    };
    let [
        town,
        gate,
        near,
        crop,
        far,
        pasture,
        shelter,
        drink,
        water,
        outward,
    ] = std::array::from_fn(|_| point());
    let graze = std::array::from_fn(|_| point());
    let water_y = float(data);
    assert!(water_y.is_finite() && drink.dist(water) <= 0.70);
    assert_eq!(outward.len(), 1.);
    let count = u16::from_le_bytes(take(data)) as usize;
    assert!(count > 0 && count * 9 <= data.len());
    let cells: Box<[Cell]> = (0..count)
        .map(|_| {
            let key = std::array::from_fn(|_| i16::from_le_bytes(take(data)));
            let exits = take::<1>(data)[0];
            let cell = Cell {
                key,
                exits,
                headings: take(data),
            };
            assert!(inlet::inside(cell.at()) && exits != 0);
            assert!(
                (0..GOALS).all(|g| {
                    let d = cell.dir(g);
                    d == lanes::STOP || d < 8 && exits & (1 << d) != 0
                }),
                "invalid rural heading"
            );
            cell
        })
        .collect();
    assert!(cells.windows(2).all(|w| w[0].key < w[1].key));
    let runs = u16::from_le_bytes(take(data)) as usize;
    assert!(runs > 0 && runs * 6 <= data.len());
    let mut min_x = f32::INFINITY;
    let mut max_x = f32::NEG_INFINITY;
    let mut width = 0_u8;
    let treads: Box<[Tread]> = (0..runs)
        .map(|_| {
            let [a, b] =
                std::array::from_fn(|_| cells[u16::from_le_bytes(take(data)) as usize].at());
            let [cm, load] = take(data);
            assert!(a != b && cm > 0 && load > 0);
            assert!((a.x - b.x).abs() <= STEP && (a.z - b.z).abs() <= STEP);
            min_x = min_x.min(a.x);
            max_x = max_x.max(a.x);
            width = width.max(cm);
            Tread {
                a,
                b,
                half_width: cm as f32 * 0.01,
                pressure: load as f32 / 255.,
            }
        })
        .collect();
    assert!(treads.windows(2).all(|pair| pair[0].a.z <= pair[1].a.z));
    let r = STEP + width as f32 * 0.01 + 0.001;
    let farm = Farm {
        farmer,
        crop_side,
        town,
        gate,
        rows: [near, crop, far],
        pasture,
        shelter,
        drink,
        water,
        water_y,
        outward,
        graze,
        cells,
        tread_min: p(min_x - r, treads[0].a.z - r),
        tread_max: p(max_x + r, treads[runs - 1].a.z + r),
        tread_reach: r,
        treads,
    };
    for (g, q) in farm.goals().into_iter().enumerate() {
        let i = farm.cell(q).expect("disconnected farm destination");
        assert_eq!(farm.cells[i].dir(g), lanes::STOP);
    }
    farm
}
