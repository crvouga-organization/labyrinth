//! At most two solo walks, only when creating a run. Keep the actual winning
//! layout (including its seed) and discard all state from the trial.
use super::*;
use scenario::Walk;

const FALLBACK_SEED: u64 = 7;
const WALK_LIMIT: u32 = 2_000;

pub(super) fn select(candidate: Layout, rules: Rules) -> Layout {
    if solvable(&candidate, rules) {
        return candidate;
    }
    let fallback = layout(FALLBACK_SEED, rules);
    assert!(
        solvable(&fallback, rules),
        "solo route failed for seed {} and fallback {FALLBACK_SEED}",
        candidate.seed
    );
    fallback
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
        trial.step([Some(input), None, None, None]);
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
            if !loaded {
                eprintln!("seed={} done={} held={held} loaded={loaded} plate={:?} weight={:?} load={} at step={} latched={} won={} pos={:?}", map.seed, v.tick,map.plate,v.barrel.pos,v.load,walk.index,v.latched,v.won,player.body.pos);
            }
            return loaded && v.latched && v.won && player.trophy && player.body.pos.len() < 0.2;
        }
    }
    let v=trial.view();
    eprintln!("seed={} timeout held={held} loaded={loaded} plate={:?} weight={:?} load={} at step={} latched={} won={} pos={:?}", map.seed,map.plate,v.barrel.pos,v.load,walk.index,v.latched,v.won,v.players[0].body.pos);
    false
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn blocked_approach_falls_back() {
        let rules = Rules::load();
        let mut blocked = layout(42, rules);
        blocked.blocks.push(Block {
            center: p(0., 9.),
            half: p(2., 0.5),
            top: 4.,
        });
        let chosen = select(blocked, rules);
        assert_eq!(chosen.seed, FALLBACK_SEED);
    }

    #[test]
    #[should_panic(expected = "solo route failed for seed 42 and fallback 7")]
    fn unusable_fallback_is_never_served() {
        // Fault injection: no mass in either trial can open the gate.
        let mut rules = Rules::load();
        rules.scale.threshold_kg = f32::MAX;
        select(layout(42, rules), rules);
    }
}
