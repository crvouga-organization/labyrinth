//! Public inputs only. Survey the walk a second client actually sees.
use sim::Expedition;
use wire::*;
#[test]
fn detour_to_a_mature_tree_and_return_before_close() {
    // Leave enough daylight to detour and traverse this bank. Measure the
    // result against the actual gate clock rather than a video duration.
    let mut w = Expedition::fixture_at_clock(7, DUSK - 515 * HZ);
    w.join(0);
    w.join(1);
    let (_, _, tree) = scenario::detour(w.map().seed).expect("off-road walk");
    let mut first = scenario::Walk::excursion(w.map(), true);
    let mut second = scenario::Walk::scout(w.map());
    let mut reached = [false; 5];
    let mut distance = 0.;
    let mut prior = w.view().players[0].body.pos;
    for i in 0..scenario::VOYAGE_TICKS {
        let v = w.view();
        let p = v.players[0].body.pos;
        distance += p.dist(prior);
        prior = p;
        let milestones = [
            p.dist(inlet::site(w.map().seed).exit) < 0.5,
            p.dist(tree) < 4.3,
            valley::gates(w.map().seed)[0].center.dist(p) < 1.8,
            v.found,
            v.won && v.crossing.ship() && flagship::aboard(w.map().seed, p),
        ];
        for j in 0..milestones.len() {
            if milestones[j] && !reached[j] {
                reached[j] = true;
                println!(
                    "{} at tick {} ({:.1} s, {:.1} m, light {})",
                    ["edge", "stand", "threshold", "prize", "home"][j],
                    i,
                    i as f32 / HZ as f32,
                    distance,
                    v.clock
                );
            }
        }
        if first.done() {
            break;
        }
        let input = if i >= 87 {
            Some(first.next(v, 0))
        } else {
            None
        };
        let scout = if i >= 122 && !second.done() {
            Some(second.next(v, 1))
        } else {
            None
        };
        w.step([input, scout, None, None]);
        if i == 1860 {
            w = Expedition::restore(&w.checkpoint()).unwrap();
        }
    }
    assert_eq!(
        reached,
        [true; 5],
        "leg {} {} at {:?}, ticks {}, latched {}, first {:?} second {:?}, scout {} {} at {:?}",
        first.index,
        first.pending(),
        prior,
        w.view().tick,
        w.view().latched,
        w.view().players[0].life,
        w.view().players[1].life,
        second.index,
        second.pending(),
        w.view().players[1].body.pos,
    );
    assert!(w.view().latched && w.view().won && w.view().clock < NIGHT);
}
