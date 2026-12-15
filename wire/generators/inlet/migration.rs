//! Move a continuous channel within its own catchment before depositing the
//! floodplain. The raster fixes contributions, spring and outfall. It does
//! not prescribe every bank tangent. Lengths below are metres.
use super::{P, ease, p};

/// The course is ordered from the sea up to the spring. Carry a decaying
/// trace of the outer-bank load downstream. A tall, resistant bank pushes
/// the cut the other way. In a straight uniform valley neither force acts.
pub(super) fn migrate(route: &mut [P], resistance: impl Fn(P) -> f32) {
    let last = route.len() - 1;
    let survey = route.to_vec();
    let mut outer = p(0., 0.);
    for k in (1..last).rev() {
        let at = survey[k];
        let upstream = survey[(k + 3).min(last)];
        let downstream = survey[k.saturating_sub(3)];
        let along = (downstream - upstream).unit();
        let side = p(-along.z, along.x);
        let bend = (at - upstream).unit() - (downstream - at).unit();
        let reach = at.dist(survey[k + 1]);
        let memory = 6. / (6. + reach);
        outer = outer * memory + bend * (1. - memory);
        let near = resistance(at + side * 3.);
        let far = resistance(at - side * 3.);
        // The search paths are spaced at least 16 m apart. Keep the
        // reworked channel within one bank width of its old thalweg.
        let push = 1.6 * (far - near) + 6. * outer.dot(side);
        let drift = 2. * push / (1. + push.abs());
        let anchor = ease(at.dist(survey[0]).min(at.dist(survey[last])) / 12.);
        route[k] = at + side * (drift * anchor);
    }
    // Resist kinks shorter than a channel width. Diffuse the displacement
    // only, so a straight reach with balanced banks stays on its old bed.
    let mut shift: Vec<_> = route.iter().zip(&survey).map(|(a, b)| *a - *b).collect();
    for _ in 0..4 {
        let mut prev = shift[0];
        for k in 1..last {
            let here = shift[k];
            shift[k] = (prev + here * 2. + shift[k + 1]) * 0.25;
            prev = here;
        }
    }
    for k in 1..last {
        route[k] = survey[k] + shift[k];
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn balanced_banks_preserve_the_bed_but_a_ledge_moves_the_same_water() {
        let survey: Vec<_> = (0..=50).map(|i| p(0., i as f32 * 2.)).collect();
        let mut course = survey.clone();
        migrate(&mut course, |_| 5.);
        assert_eq!(course, survey);
        migrate(&mut course, |q| {
            if q.x > 0. && (30. ..60.).contains(&q.z) {
                1.
            } else {
                0.
            }
        });
        assert!(course[22].x < -0.75);
        assert_eq!(course[0], survey[0]);
        assert_eq!(course[50], survey[50]);
        assert!(course.iter().zip(&survey).all(|(a, b)| a.dist(*b) < 2.));
        assert!(course.windows(2).all(|ab| ab[1].z > ab[0].z));
        let mut rotated: Vec<_> = survey.iter().map(|q| p(-q.z, q.x)).collect();
        migrate(&mut rotated, |q| {
            if q.z > 0. && (30. ..60.).contains(&-q.x) {
                1.
            } else {
                0.
            }
        });
        for (a, b) in course.into_iter().zip(rotated) {
            assert!(p(-a.z, a.x).dist(b) < 1e-5);
        }
    }

    #[test]
    fn an_upstream_bend_moves_the_lower_bank_without_a_random_offset() {
        let mut course: Vec<_> = (0..=50)
            .map(|i| p((i as f32 - 25.).max(0.), 2. * i as f32))
            .collect();
        migrate(&mut course, |_| 0.);
        assert!(course[22].x < -0.2);
        assert_eq!(course[45].x, 20.);
    }
}
