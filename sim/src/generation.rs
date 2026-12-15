//! Try the requested layout, one deterministic retry, then the reference route.
//! Only the accepted layout and its seed survive the trial.
use super::*;
use scenario::Walk;

const FALLBACK_SEED: u64 = 7;
const WALK_LIMIT: u32 = 2_800;

pub(super) fn select(seed: u64, rules: Rules) -> Layout {
    certified(seed, rules, solvable)
}

fn certified(seed: u64, rules: Rules, mut check: impl FnMut(&Layout, Rules) -> bool) -> Layout {
    let seeds = [seed, stream(seed, 48), FALLBACK_SEED];
    seeds
        .into_iter()
        .map(|s| layout(s, rules))
        .find(|map| check(map, rules))
        .unwrap_or_else(|| {
            panic!("solo route failed for all seeds {seeds:?}, repeat cargo xtask sim {seed}")
        })
}

fn solvable(map: &Layout, rules: Rules) -> bool {
    let mut trial = Expedition::from_layout(map.clone(), rules);
    trial.join(0);
    let mut walk = Walk::route(map, false);
    let mut held = false;
    let mut loaded = false;
    for _ in 0..WALK_LIMIT {
        let input = walk.next(trial.view(), 0);
        // A normal weight run must never reset the prop, sleep or start another run.
        if !matches!(input.action, Action::None | Action::Use) {
            return false;
        }
        let mut commands = [None; MAX];
        commands[0] = Some(input);
        trial.step(commands);
        let v = trial.view();
        let player = v.players[0];
        if v.clock >= DUSK || player.life != Life::Awake {
            return false;
        }
        held |= v.holder == Some(0);
        // A grazer may nudge the weight after release. Observe placement when
        // it happens, then let the physical crossing and latch prove clearance.
        loaded |= held
            && v.holder.is_none()
            && !v.latched
            && v.barrel.pos.dist(map.plate) < map.half_plate
            && v.load >= rules.scale.weight_kg;
        if walk.done() {
            return loaded
                && v.latched
                && v.won
                && player.trophy
                && player.body.pos.dist(wire::START) < 0.2;
        }
    }
    false
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn loss_of_support_tries_one_alternate_then_the_reference() {
        // Inject a jammed plate on earlier attempts. Certification still runs
        // through the same walk, including on the last-resort district.
        for failures in [1, 2] {
            let mut attempts = Vec::new();
            let map = certified(33, Rules::load(), |candidate, mut rules| {
                if attempts.len() < failures {
                    rules.scale.threshold_kg = f32::MAX;
                }
                attempts.push(candidate.seed);
                solvable(candidate, rules)
            });
            let expected = [33, stream(33, 48), FALLBACK_SEED];
            assert_eq!(attempts, expected[..=failures]);
            assert_eq!(map.seed, expected[failures]);
        }
    }

    #[test]
    #[should_panic(expected = "solo route failed for all seeds")]
    fn unusable_fallback_is_never_served() {
        // Fault injection: no mass in any trial can open the gate.
        let mut rules = Rules::load();
        rules.scale.threshold_kg = f32::MAX;
        select(42, rules);
    }
}
