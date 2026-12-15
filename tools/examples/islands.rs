//! Offline release review. Trace public inputs, never move a body or advance
//! the clock by hand. Standard output is NDJSON, one result per island.
//! cargo run --release --locked -p tools --example islands > .local/islands.jsonl
use serde_json::json;
use wire::{self, *};

#[path = "../src/visibility.rs"]
mod visibility;

/// Count a body traversing the actual opening, never a close pass parallel
/// to a shutter or a walk across the same plane in another corridor.
fn through(door: valley::Portal, from: P, to: P, inward: bool) -> bool {
    let (a, _) = door.offset(from);
    let (b, _) = door.offset(to);
    if (a < 0.) == (b < 0.) || (a < 0.) != inward {
        return false;
    }
    let point = from + (to - from) * (a / (a - b));
    door.offset(point).1 < door.half_width
}

fn review(seed: u64) -> bool {
    let mut game = sim::Expedition::new(seed);
    game.join(0);
    let mut walk = scenario::Walk::route(game.map(), false);
    let mut last = game.view().players[0].body;
    let mut approach = visibility::Approach::default();
    let mut lifted = None;
    let mut secured = None;
    let mut catch = None;
    let mut shortcut_opened = None;
    let mut shortcut_return = None;
    let mut cargo_return = None;
    let mut last_glass = game.view().cargo.item.pos;
    let mut through_lock = None;
    let mut through_entrance = None;
    let mut loaded_m = 0.;
    let site = valley::lock::site(seed);
    let mut first_unseal = None;
    let mut via = [false; valley::wicket::COUNT];
    let mut metres = 0_f32;
    let gate = valley::gates(seed)[0];
    for _ in 0..scenario::VOYAGE_TICKS {
        let input = walk.next(game.view(), 0);
        game.step([Some(input), None, None, None]);
        let v = game.view();
        if v.lock.caught {
            catch.get_or_insert(v.tick);
        }
        if v.lock.shortcut_lift > 2.4 {
            shortcut_opened.get_or_insert(v.tick);
        }
        let this = v.players[0].body;
        let delta = this.pos.dist(last.pos).hypot(this.y - last.y);
        if through(site.gate, last.pos, this.pos, true) {
            through_lock.get_or_insert(v.tick);
        }
        if v.cargo.grip.held_by(0) {
            loaded_m += delta;
            if through(site.shortcut, last.pos, this.pos, false) {
                shortcut_return.get_or_insert(v.tick);
            }
            if through(site.shortcut, last_glass, v.cargo.item.pos, false) {
                cargo_return.get_or_insert(v.tick);
            }
            if through(gate, last.pos, this.pos, false) {
                through_entrance.get_or_insert(v.tick);
            }
        }
        last_glass = v.cargo.item.pos;
        if v.tick >= harbor::ARRIVAL as u64 {
            metres += delta;
        }
        approach.observe(seed, v);
        if lifted.is_none() && v.cargo.grip.held_by(0) {
            lifted = Some(v.tick);
        }
        for (i, leaves) in v.wickets.iter().enumerate() {
            if leaves.iter().any(|a| *a > 0.24) {
                via[i] = true;
                first_unseal.get_or_insert(v.tick);
            }
        }
        if secured.is_none() && v.won {
            secured = Some(v.tick);
        }
        if walk.done() {
            break;
        }
        last = this;
    }
    let v = game.view();
    let visibility::Approach {
        entry,
        mouth,
        first_view,
        road,
        visible: actual,
        ..
    } = approach;
    let early = entry.zip(mouth).map(|(a, b)| (b - a) as f32 / HZ as f32);
    let (again, same_pickup, long_m, walked_back) = control(seed);
    let saved_ticks = again.zip(secured).map(|(old, new)| old as i64 - new as i64);
    let success = lifted.zip(secured).is_some_and(|(a, b)| a < b)
        && saved_ticks.is_some_and(|ticks| ticks > 0)
        && catch
            .zip(shortcut_opened)
            .is_some_and(|(pin, opened)| pin < opened)
        && shortcut_opened
            .zip(shortcut_return)
            .is_some_and(|(opened, crossing)| opened < crossing)
        && catch.zip(through_lock).is_some_and(|(a, b)| a < b)
        && through_lock.zip(lifted).is_some_and(|(a, b)| a < b)
        && lifted.zip(cargo_return).is_some_and(|(a, b)| a < b)
        && cargo_return
            .zip(through_entrance)
            .is_some_and(|(a, b)| a < b)
        && through_entrance.zip(secured).is_some_and(|(a, b)| a < b)
        && walked_back
        && long_m > loaded_m
        && same_pickup == lifted
        && v.won
        && v.cargo.grip == harbor::Grip::Secured
        && walk.done()
        && mouth.is_some()
        && road >= 90.;
    let cells = valley::bays(seed);
    let occupied = cells
        .iter()
        .filter(|&&cell| cell & valley::grid::ACTIVE != 0)
        .count();
    let links = cells
        .iter()
        .map(|c| (c & 15).count_ones() as usize)
        .sum::<usize>()
        / 2;
    println!(
        "{}",
        json!({
            "world_id":seed.to_string(), "seed":seed, "success":success, "houses":terrain::plots(seed).len(),
            "gate_m":gate.center, "gate_floor_m":gate.base, "dry_cells":occupied,
            "loops":links+1-occupied,"wall_runs":valley::walls(seed).len(),
            "district_catch":catch,"shortcut_lifted":shortcut_opened,"return_through":shortcut_return,
            "entered_district":through_lock, "cargo_through":cargo_return,
            "loaded_exit":through_entrance,"carried_m":loaded_m,
            "carried_retracing_m":long_m, "saved_m":long_m-loaded_m,
            "press_m":site.plate,"shortcut_m":site.shortcut.center,"last_step":walk.index,
            "country_m":road,"country_s":early, "walked_m":metres, "saddle_tick":first_view.map(|v|v.0), "first_view_m": first_view.map(|v|v.1), "first_heading":first_view.map(|v|v.2),
            "gate_tick":mouth,"took_tick":lifted,"secured_tick":secured, "last_tick":v.tick,
            "opened":via, "push_tick":first_unseal,"retrace_tick":again,"saved_ticks":saved_ticks,
            "multi_rays_of_79":actual.map(|q|q.0), "visible_runs":actual.map(|q|q.1),
            "max_silhouettes":actual.map(|q|q.2), "last_pos_m":v.players[0].body.pos,
        })
    );
    success
}
fn control(seed: u64) -> (Option<u64>, Option<u64>, f32, bool) {
    let mut game = sim::Expedition::new(seed);
    game.join(0);
    let mut walk = scenario::Walk::retrace(game.map(), false);
    let mut last = game.view().players[0].body;
    let mut back = false;
    let mut loaded_m = 0.;
    let site = valley::lock::site(seed);
    let mut lifted = None;
    // The main voyage must finish before dusk. In the comparison the
    // carrier can already be outside the closing gate and have a stretch
    // of trail left. Keep time, the mechanisms and all physics running.
    for _ in 0..DAY {
        let input = walk.next(game.view(), 0);
        game.step([Some(input), None, None, None]);
        let v = game.view();
        let this = v.players[0].body;
        if v.cargo.grip.held_by(0) {
            lifted.get_or_insert(v.tick);
            loaded_m += this.pos.dist(last.pos).hypot(this.y - last.y);
            back |= through(site.gate, last.pos, this.pos, false);
        } else if lifted.is_some() && !v.won {
            eprintln!(
                "retrace dropped on {seed} {:?} at tick {} near {:?} while carrying through {:?}",
                v.cargo,
                v.tick,
                v.players[0].body.pos,
                valley::lock::site(seed).plate
            );
            break;
        }
        last = this;
        if v.won {
            return (Some(v.tick), lifted, loaded_m, back);
        }
    }
    eprintln!(
        "retrace stalled on island {seed}, step {}, at {:?}, cargo {:?}, socket {:?}.",
        walk.index,
        game.view().players[0].body.pos,
        game.view().cargo,
        harbor::cradle(seed, game.view().tick)
    );
    (None, lifted, loaded_m, back)
}
fn main() {
    let mut args = std::env::args()
        .skip(1)
        .map(|s| s.parse::<u64>().expect("unsigned seed"))
        .peekable();
    let seeds: Vec<_> = if args.peek().is_some() {
        args.collect()
    } else {
        worlds::installed().to_vec()
    };
    let mut failed = 0;
    for seed in seeds {
        worlds::try_slot(seed).unwrap_or_else(|e| panic!("{e}"));
        failed += usize::from(!review(seed));
    }
    assert_eq!(
        failed, 0,
        "some expeditions failed to return, see the corresponding survey rows"
    );
}

#[test]
fn loaded_return_requires_the_right_direction_and_a_clear_jamb() {
    for outward in [p(1., 0.), p(0., 1.), p(-1., 0.), p(0., -1.)] {
        let door = valley::Portal {
            center: p(35., -17.),
            outward,
            base: 14.,
            half_width: 2.,
        };
        let jamb = p(outward.z, -outward.x) * door.half_width;
        let a = door.along(0.1);
        let b = door.along(-0.3);
        assert!(through(door, a, b, false));
        assert!(!through(door, b, a, false));
        assert!(through(door, b, a, true));
        assert!(!through(door, a + jamb, b + jamb, false));
        assert!(!through(door, a, door.along(0.01), false));
        assert!(!through(door, door.center - jamb, door.center + jamb, true));
        // A skew crossing just inside the jamb still reaches the opening.
        assert!(through(door, a + jamb, b, false));
        assert!(!through(door, a + jamb * 1.5, b, false));
    }
}
