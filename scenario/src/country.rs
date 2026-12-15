//! Review walks sample existing terrain. No review route is present in the
//! world banks, used for player control or visible to the simulation.
use wire::{P, harbor, haven, inlet, p, region, regrowth, tracks, valley};

pub fn dry(seed: u64, q: P) -> bool {
    let floor = region::height(seed, q.x, q.z);
    floor > harbor::SEA + 0.35
        && inlet::water(seed, q).is_none()
        && haven::site(seed)
            .pond_stage(q)
            .is_none_or(|y| floor >= y + 0.04)
}

/// Use the same fitted stem and outcrop extents as the streamed colliders.
/// Shrubs and soft fronds can be walked through. A zero-length segment
/// tests standing room at a single point.
pub fn clear(seed: u64, a: P, b: P, margin: f32) -> bool {
    let d = b - a;
    let len2 = d.dot(d).max(f32::EPSILON);
    let outside = |q: P, r: f32| {
        let at = a + d * ((q - a).dot(d) / len2).clamp(0., 1.);
        at.dist(q) > margin + r
    };
    let (x0, z0) = region::key(p(a.x.min(b.x), a.z.min(b.z)));
    let (x1, z1) = region::key(p(a.x.max(b.x), a.z.max(b.z)));
    // Include adjacent ownership tiles for overhangs and border trunks.
    (x0 - 1..=x1 + 1).all(|x| {
        (z0 - 1..=z1 + 1).all(|z| {
            let tile = (x, z);
            regrowth::in_tile(seed, tile).iter().all(|r| {
                let radius = r.solid_radius();
                radius == 0. || outside(r.pos, radius)
            }) && region::trees(seed, tile)
                .iter()
                .all(|tree| outside(tree.pos, tree.radius()))
        })
    })
}

fn supported(seed: u64, start: P, foot: P) -> bool {
    if tracks::distance(seed, foot) < 3.5 || !clear(seed, start, foot, 0.7) {
        return false;
    }
    let distance = start.dist(foot);
    let n = (distance * 4.).ceil() as usize;
    let run = distance / n as f32;
    let mut floor = region::height(seed, start.x, start.z);
    (1..=n).all(|i| {
        let q = start + (foot - start) * (i as f32 / n as f32);
        let h = region::height(seed, q.x, q.z);
        let rise = (h - floor).abs();
        floor = h;
        rise < 0.53 * run
            && dry(seed, q)
            && !region::site(seed, q.x, q.z)
            && !valley::works(seed, q)
    })
}

/// The nearest mature stand can be beyond the first row of fields.
/// Rank candidates by extra travel and consider both kinds of solid tree.
pub fn detour(seed: u64) -> Option<(P, P, P)> {
    let road = tracks::road(seed);
    let mut choices = Vec::new();
    for &start in &road[1..] {
        if start.dist(road[0]) < 14. {
            continue;
        }
        let mut add = |pos: P, height: f32| {
            let d = start.dist(pos);
            if (9. ..=64.).contains(&d) && height >= 8. {
                choices.push((d, start, pos));
            }
        };
        let (x, z) = region::key(start);
        for i in x - 2..=x + 2 {
            for j in z - 2..=z + 2 {
                for tree in region::trees(seed, (i, j)) {
                    add(tree.pos, tree.height);
                }
                for plant in regrowth::in_tile(seed, (i, j)) {
                    if plant.model == regrowth::TREE {
                        add(plant.pos, plant.height());
                    }
                }
            }
        }
    }
    choices.sort_by(|a, b| a.0.total_cmp(&b.0));
    choices.into_iter().find_map(|(_, start, tree)| {
        let foot = tree + (start - tree).unit() * 3.1;
        supported(seed, start, foot).then_some((start, foot, tree))
    })
}
