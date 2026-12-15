//! Public-input walkers share narrow paths. Walk past an approaching
//! companion on the right, then resume the original bearing. Player input
//! and contacts stay untouched.
use wire::{P, View, forward, p};

/// A bend in a path can be shared. Two walkers pressing on the same
/// bend cannot both put their centres there. Credit the passage when
/// their footprints straddle that point. Stops for interactions still
/// require the original precision.
pub(super) fn sharing(v: &View, me: usize, goal: P) -> bool {
    let body = v.players[me].body;
    let delta = goal - body.pos;
    delta.len() <= 0.42
        && v.players.iter().enumerate().any(|(id, player)| {
            let other = player.body;
            id != me
                && other.alive
                && (body.y - other.y).abs() < 1.5
                && straddle(delta, goal - other.pos)
        })
}

fn straddle(ours: P, theirs: P) -> bool {
    // 31 cm player radius with space for a single 30 Hz walking step.
    theirs.len() <= 0.42 && ours.dot(theirs) < 0.
}

pub(super) fn steer(v: &View, me: usize, goal: P) -> P {
    let body = v.players[me].body;
    let direction = goal.unit();
    let oncoming = v.players.iter().enumerate().filter_map(|(id, player)| {
        let other = player.body;
        (id != me
            && other.alive
            && (body.y - other.y).abs() < 1.5
            && forward(other.yaw).dot(direction) < -0.5)
            .then_some(other.pos - body.pos)
    });
    give_way(goal, oncoming)
}

fn give_way(goal: P, others: impl Iterator<Item = P>) -> P {
    let direction = goal.unit();
    let right = p(direction.z, -direction.x);
    let clearance = 0.75;
    let mut nearest = (goal.len() + 0.18).min(1.85);
    let mut side = 0.;
    for offset in others {
        let along = direction.dot(offset);
        let cross = right.dot(offset);
        if along > 0. && along < nearest && cross.abs() < clearance {
            nearest = along;
            let sign = if cross > 0.12 { -1. } else { 1. };
            side = sign * (clearance - sign * cross) / along.max(0.45);
        }
    }
    if side == 0. {
        direction
    } else {
        (direction + right * side).unit()
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn sharing_a_bend_requires_both_walkers_at_the_turn() {
        for i in 0..16 {
            let a = (i as f32) * std::f32::consts::PI / 8.;
            let dir = p(a.sin(), a.cos());
            let near = dir * 0.29;
            assert!(straddle(near, dir * -0.33));
            assert!(!straddle(near, dir * -0.60));
            assert!(!straddle(near, dir * 0.33));
        }
    }

    #[test]
    fn approaching_walkers_split_and_then_close_the_gap() {
        let east = p(3., 0.);
        let mut a = p(-1., 0.);
        let mut b = p(1., 0.);
        for _ in 0..35 {
            let left = give_way(east - a, std::iter::once(b - a));
            let right = give_way(east * -1. - b, std::iter::once(a - b));
            a = a + left * 0.1;
            b = b + right * 0.1;
            assert!(a.dist(b) > 0.62);
        }
        assert!(a.x > 2. && b.x < -2.);
        assert!(a.z.abs() < 0.15 && b.z.abs() < 0.15);
    }
}
