//! Geography shared by the offline catchment and masonry compilers.
//! Never create hills to fit an entrance. The original relief survives
//! except for short retaining cuts around structures on measured shelves.
//! Local grade envelopes follow Hnaidi et al., feature-based terrain.
//! https://perso.liris.cnrs.fr/egalin/Articles/2010-terrain.pdf
use crate::{
    P, p, stream,
    valley::{Portal, grid::BAYS, lock},
};
use std::sync::OnceLock;

const RECORD: usize = 48 + 2 * BAYS;
static BANK: &[u8] = include_bytes!("../../../content/current/reserve.pack");

#[derive(Clone, Copy)]
pub struct Formation {
    pub gate: Portal,
    pub recess: f32,
    pub upper: &'static [u8],
    pub heading: f32,
    pub shoulder: f32,
    pressure: lock::Site,
    pub zones: &'static [u8],
}

fn decode(seed: u64, bytes: &'static [u8]) -> Formation {
    assert_eq!(&bytes[..8], &seed.to_le_bytes());
    let [x, z, sill, a, b, head, shoulder, dx, dz, recess] = std::array::from_fn(|i| {
        f32::from_le_bytes(bytes[8 + 4 * i..12 + 4 * i].try_into().unwrap())
    });
    // The division between catchments bends with the difference between
    // the surveyed bearing of the two cuts and the natural rock strike.
    let phase = (stream(seed, 0x7269_6467) >> 40) as f32 / 16777216.;
    let heading = (x - a).atan2(b - z) * 0.23 + (phase - 0.5) * 0.34;
    Formation {
        gate: Portal {
            center: p(x, z),
            outward: p(dx, dz),
            half_width: 2.,
            base: sill,
        },
        recess,
        upper: &bytes[48 + BAYS..],
        heading,
        shoulder,
        pressure: lock::Site::new(p(a, b), head, shoulder),
        zones: &bytes[48..48 + BAYS],
    }
}

impl Formation {
    pub fn for_page(seed: u64) -> Self {
        static CACHE: OnceLock<Vec<Formation>> = OnceLock::new();
        let plans = CACHE.get_or_init(|| {
            let data = crate::content::resident("reserve", BANK, b"MILLr102", 180_000)
                .expect("validate the five-ring land survey");
            let ids = crate::worlds::installed();
            assert_eq!(data.len(), ids.len() * RECORD);
            data.chunks_exact(RECORD)
                .zip(ids)
                .map(|(row, &seed)| decode(seed, row))
                .collect()
        });
        plans[crate::worlds::slot(seed)]
    }

    pub fn lock(self) -> lock::Site {
        self.pressure
    }

    /// Clamp only the excess. Inside each footing the bearing is level.
    /// A natural surface within the permitted grade remains untouched.
    pub fn height(self, q: P, natural: f32, exposure: f32) -> f32 {
        let d = q - self.pressure.gate.center;
        let margin = (d.x.abs() - 10.)
            .max(0.)
            .hypot((-16. - d.z).max(d.z - 2.).max(0.));
        let shelf = |h: f32, base: f32, d: f32| {
            if d >= 19. {
                return h;
            }
            let band = 0.39 * d;
            let earth = h.clamp(base - band, base + band);
            super::blend(earth, h, (d - 10.) / 9.)
        };
        let h = shelf(natural, self.pressure.gate.base, margin);
        let (along, side) = self.gate.offset(q);
        let apron = (side - 4.).max(0.).hypot((along.abs() - 2.).max(0.));
        let grade = shelf(h, self.gate.base, apron);
        // Both foundations were reserved on dry ground. Fading the cut
        // underneath a runner leaves a step that blocks the person pushing
        // it. Resume the coastal taper outside the bearing, over one bay.
        let support = 1. - margin.min(apron) / crate::valley::grid::SPAN;
        super::blend(natural, grade, exposure.max(support))
    }
}
