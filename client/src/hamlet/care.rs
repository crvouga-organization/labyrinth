//! At upload, combine the house workshop's baked runoff and repairs with
//! the last inhabited season. No new meshes, material slots or frame work.
//! The workshop's reference for staining is Dorsey et al. (1996),
//! https://graphics.stanford.edu/papers/flow/
use super::*;

#[cfg(test)]
mod tests;

// MILLh002 reserves the unused yard-soil slot for perishable display
// faces. Older banks have only untagged stock. See houses/mesh.rs.
const CATCH: u8 = 6;

#[derive(Clone, Copy)]
pub(super) struct Care {
    pub loss: f32,
    empty: bool,
    ground: f32,
    rain: f32,
    age: f32,
    sun: Vec3,
}

impl Care {
    fn tenancy(port: &commerce::Port, tenant: Option<&town::Household>) -> (bool, f32) {
        // A vacant census predates the last trading years. A failed port
        // can have a whole street of recently occupied, sound houses.
        let vacant = tenant.filter(|h| h.residents == 0);
        let empty = port.abandoned || vacant.is_some();
        let shortage = f32::from(port.ledger.failures) / f32::from(commerce::format::FAILURE);
        let loss = if let Some(h) = vacant {
            let years = f32::from(h.vacant_for) * f32::from(town::COHORT_YEARS);
            1. - 0.36 / (1. + years / 20.)
        } else if port.abandoned {
            0.55 + 0.20 * shortage
        } else {
            0.18 * shortage
        };
        (empty, loss)
    }

    pub fn new(
        house: &House,
        island: &biome::Island,
        port: &commerce::Port,
        tenant: Option<&town::Household>,
    ) -> Self {
        let (empty, loss) = Self::tenancy(port, tenant);
        let ledger = &port.ledger;
        let weather = ledger
            .recent()
            .iter()
            .map(|y| f32::from(y.rain) + f32::from(y.storm))
            .sum::<f32>()
            / (200. * f32::from(ledger.years.max(1)));
        Self {
            loss,
            empty,
            ground: f32::from(house.damp) / 255.,
            rain: 0.5 * (island.climate.humidity + weather),
            age: f32::from(house.patina) / 255.,
            sun: Vec3::from_array(lab_paint::horizon::SUN).normalize(),
        }
    }

    pub fn stock(self, mut face: kit::Face) -> Option<kit::Face> {
        if face.control & kit::MATERIAL == CATCH {
            if self.empty {
                return None;
            }
            face.control &= !kit::MATERIAL;
        }
        Some(face)
    }

    pub fn paint(
        self,
        b: &mut Paint,
        face: &kit::Face,
        points: &[Vec3; 4],
        normal: Vec3,
        sill: f32,
    ) {
        let n = face.len();
        let family = face.control & kit::MATERIAL;
        // surface() resets exposure. Choose the substrate before applying
        // the surveyed damp and wear. Keep glass and hardware untouched.
        b.surface(family);
        let start = b.len();
        if family != 0 {
            let height = 0.5 * (points[0].y + points[2].y) - sill;
            let foot = (1. - height / 1.12).clamp(0., 1.);
            b.exposure(
                foot * 0.26,
                self.ground * (0.16 + 0.72 * foot),
                self.age * (0.30 + 0.70 * foot),
            );
        }
        b.face(&points[..n], &face.colors[..n], normal);
        if self.loss == 0. || family == 0 {
            return;
        }

        // Sun-facing boards silver first. Shaded laps hold water longer.
        // Interpolate over the existing courses so a long plaster panel
        // stains upwards from its foot without cutting extra triangles.
        let sun = normal.normalize_or_zero().dot(self.sun).max(0.);
        for i in start..b.len() {
            let height = b.points[i][1] - sill;
            let splash = (1. - height / 1.6).clamp(0., 1.);
            let wet = (self.ground * splash + self.rain * (0.61 - 0.45 * sun)).min(1.);
            b.detail[i][1] = (b.detail[i][1] + self.loss * wet * 0.46).min(1.);
            let [r, g, blue, alpha] = b.colors[i];
            let dye = v(r, g, blue);
            let light = 0.25 * r + 0.62 * g + 0.13 * blue;
            let exposed = match family {
                // Woven hems bleach towards undyed flax.
                7 => v(1.05, 0.93, 0.68) * (light + 0.12),
                // The sawn ends and vertical posts have the same wood core.
                4 | 5 | 8 => v(1.01, 1., 0.93) * (light + 0.024 + 0.06 * sun),
                // Lime, slate and stone retain their original tonal relief.
                _ => dye.lerp(v(0.51, 0.70, 0.45) * light, 0.18 + 0.76 * wet),
            };
            let faded = dye.lerp(exposed, self.loss);
            b.colors[i] = [faded.x, faded.y, faded.z, alpha];
        }
    }
}
