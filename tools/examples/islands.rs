//! Offline release review. Trace public inputs, never move a body or advance
//! the clock by hand. Standard output is NDJSON, one result per island.
//! cargo run --release --locked -p tools --example islands > .local/islands.jsonl
use serde_json::json;
use wire::{self, *};

/// Angular skyline test from a walking eye. It is a structural proxy only,
/// before haze, vegetation, foliage, buildings and the artist's lighting.
/// Count disjoint visible courses on ground rays across a 78-degree field.
fn terraces(seed: u64, eye: P, height: f32, toward:f32) -> (usize, usize, usize) {
    let mut multi = 0;
    let mut total = 0;
    let mut most = 0;
    for i in -39..=39 {
        let direction = forward(toward + (i as f32).to_radians());
        let mut runs = Vec::new();
        for stone in valley::walls(seed) {
            // Interval of this ray inside the block's two horizontal slabs.
            let offset = stone.center - eye;
            let mut from = 0_f32;
            let mut to = 400_f32;
            for (d, h, v) in [
                (offset.x, stone.half.x, direction.x),
                (offset.z, stone.half.z, direction.z),
            ] {
                if v.abs() < 1e-6_f32 {
                    if d.abs() > h {
                        to = -1.;
                    }
                    continue;
                }
                let (a, b) = ((d - h) / v, (d + h) / v);
                from = from.max(a.min(b));
                to = to.min(a.max(b));
            }
            if to > from && from > 0. {
                runs.push((from, to, stone.top));
            }
        }
        runs.sort_by(|a, b| a.0.total_cmp(&b.0));
        let mut limit = f32::NEG_INFINITY;
        let mut range = 0.5;
        let mut edge = 0.;
        let mut seen = 0;
        for (near, far, top) in runs {
            while range < near {
                let q = eye + direction * range;
                limit = limit.max((region::height(seed, q.x, q.z) - height) / range);
                range += 0.5;
            }
            let slope = ((top - height) / near).max((top - height) / far);
            if slope > limit + 0.001 && near > edge + 1. {
                seen += 1;
            }
            edge = far.max(edge);
            limit = limit.max(slope);
        }
        multi += usize::from(seen >= 3);
        total += seen;
        most = most.max(seen);
    }
    (multi, total, most)
}

fn review(seed: u64) -> bool {
    let mut game = sim::Expedition::new(seed);
    game.join(0);
    let mut walk = scenario::Walk::route(game.map(), false);
    let mut last = game.view().players[0].body;
    let mut road = 0_f32;
    let mut entry = None;
    let mut mouth = None;
    let mut first_view = None;
    let mut next_sample = 0.;
    let mut lifted = None;
    let mut secured = None;
    let mut catch = None;
    let mut shortcut_opened = None;
    let mut shortcut_return = None;
    let site = valley::lock::site(seed);
    let mut first_unseal = None;
    let mut via = [false; valley::wicket::COUNT];
    let mut metres = 0_f32;
    let gate = valley::gates(seed)[0];
    let mut actual = None;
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
        if v.cargo.grip.held_by(0) && v.players[0].body.pos.dist(site.shortcut.center) < 1. {
            shortcut_return.get_or_insert(v.tick);
        }
        let this = v.players[0].body;
        let delta = this.pos.dist(last.pos).hypot(this.y - last.y);
        if v.tick >= harbor::ARRIVAL as u64 {
            metres += delta;
        }
        if this.pos.dist(inlet::site(seed).exit) < 0.45 && entry.is_none() {
            entry = Some(v.tick);
        }
        if entry.is_some() && mouth.is_none() {
            road += delta;
            // A curled bay can start beyond the gate's z coordinate.
            // Only count a crossing inside the actual door posts.
            let (along, side)=gate.offset(this.pos);
            if along >= 0. && along < 1. && side <= gate.half_width {
                mouth = Some(v.tick);
            }
            // Record the first view on the player's real heading. A blank
            // horizon is a reported miss. Never swivel for a better frame.
            if first_view.is_none() && road >= next_sample {
                next_sample=road+5.;
                let visibility=terraces(seed,this.pos,this.y+1.6,input.yaw);
                if visibility.0>=3 {
                    first_view=Some((v.tick,this.pos,input.yaw));
                    actual=Some(visibility);
                }
            }
        }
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
    let early = entry.zip(mouth).map(|(a, b)| (b - a) as f32 / HZ as f32);
    let (again, same_pickup) = control(seed);
    let saved_ticks = again.zip(secured).map(|(old, new)| old as i64 - new as i64);
    let success = lifted.zip(secured).is_some_and(|(a, b)| a < b)
        && saved_ticks.is_some_and(|ticks| ticks > 0)
        && catch
            .zip(shortcut_opened)
            .is_some_and(|(pin, opened)| pin < opened)
        && shortcut_opened
            .zip(shortcut_return)
            .is_some_and(|(opened, crossing)| opened < crossing)
        && same_pickup == lifted
        && v.won
        && v.cargo.grip == harbor::Grip::Secured
        && walk.done()
        && mouth.is_some() && road >= 90.;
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
            "seed":seed, "success":success, "houses":terrain::plots(seed).len(),
            "gate_m":gate.center, "gate_floor_m":gate.base, "dry_cells":occupied,
            "loops":links+1-occupied,"wall_runs":valley::walls(seed).len(),
            "district_catch":catch,"shortcut_lifted":shortcut_opened,"return_through":shortcut_return,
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
fn control(seed: u64) -> (Option<u64>, Option<u64>) {
    let mut game = sim::Expedition::new(seed);
    game.join(0);
    let mut walk = scenario::Walk::retrace(game.map(), false);
    let mut lifted = None;
    for _ in 0..scenario::VOYAGE_TICKS {
        let input = walk.next(game.view(), 0);
        game.step([Some(input), None, None, None]);
        let v = game.view();
        if v.cargo.grip.held_by(0) {
            lifted.get_or_insert(v.tick);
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
        if v.won {
            return (Some(v.tick), lifted);
        }
    }
    eprintln!(
        "retrace stalled on island {seed}, step {}, at {:?}, cargo {:?}, socket {:?}.",
        walk.index,
        game.view().players[0].body.pos,
        game.view().cargo,
        harbor::cradle(seed, game.view().tick)
    );
    (None, lifted)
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
