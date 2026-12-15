//! The empty cradle and the gallery share the same deck. Only an ordinary
//! successful expedition can put a seal on the rack in the next one.
use super::*;

pub(super) fn visit(
    seed: u64,
    pose: &str,
    film: bool,
    night: bool,
) -> Result<(Expedition, serde_json::Value)> {
    let mut game = Expedition::new(seed);
    game.join(0);
    let mut evidence = json!({});
    let mut unseal = None;
    if pose != "cradle" {
        let mut walk = scenario::Walk::route(game.map(), false);
        for _ in 0..scenario::VOYAGE_TICKS {
            let v = game.view();
            if v.won || walk.done() {
                break;
            }
            let index = walk.index;
            let input = walk.next(v, 0);
            if pose == "chest"
                && input.action == Action::Use
                && v.handling(game.map(), 0) == Some(harbor::Handling::Unseal)
            {
                // Resume precisely at Use so the film includes the hinge
                // motion and the subsequent lift, with no held prop.
                unseal = Some((index, v.tick));
                break;
            }
            game.step([Some(input), None, None, None]);
        }
    }
    game = Expedition::restore(&game.checkpoint())?;
    let (target, height) = match pose {
        "cradle" => {
            let v = game.view();
            if v.hold.count() != 0 || !v.crossing.ship() || v.cargo.grip != harbor::Grip::Free {
                return Err("expected an empty cradle alongside the launch".into());
            }
            (flagship::cradle(seed), harbor::DECK + harbor::HALF_HEIGHT)
        }
        "chest" => {
            let (index, tick) =
                unseal.ok_or_else(|| format!("could not reach the sealed coffer on {seed}"))?;
            if game.view().handling(game.map(), 0) != Some(harbor::Handling::Unseal) {
                return Err(format!("coffer out of reach on {seed} after reload").into());
            }
            evidence = json!({"step":index,"unseal_tick":tick});
            if !film {
                let mut walk = scenario::Walk::resume_return(game.map(), index, game.view());
                for _ in 0..=voyage::OPEN {
                    if game.view().crossing.open() {
                        break;
                    }
                    let input = walk.next(game.view(), 0);
                    game.step([Some(input), None, None, None]);
                }
                if !game.view().crossing.open()
                    || game.view().handling(game.map(), 0) != Some(harbor::Handling::Lift)
                {
                    return Err("the lid never cleared the reachable prize".into());
                }
                evidence["opened_tick"] = json!(game.view().tick);
            }
            let q = game.map().prize;
            let floor = region::height(seed, q.x, q.z);
            (q, floor + (voyage::RIM + voyage::CROWN) * 0.5)
        }
        "hold" => {
            let v = game.view();
            let previous = v.hold;
            if !v.won
                || v.cargo.grip != harbor::Grip::Secured
                || !v.players[0].trophy
                || previous.count() != 1
                || previous.recent().last() != Some(seed)
            {
                return Err(format!("no secured prize after reloading voyage {seed}").into());
            }
            let run = v.run;
            let next = worlds::next(seed, u64::from(run));
            evidence = json!({"secured_tick":v.tick,"secured_hash":game.hash(),
                "trophy_seed":seed,"hold_count":previous.count()});
            let new = Input {
                seq: v.players[0].ack + 1,
                action: Action::New,
                ..Input::default()
            };
            game.step([Some(new), None, None, None]);
            game = Expedition::restore(&game.checkpoint())?;
            let v = game.view();
            if game.map().seed != next
                || v.run != run.wrapping_add(1)
                || v.won
                || v.hold != previous
                || !v.players[0].trophy
                || !v.crossing.ship()
                || v.cargo.grip != harbor::Grip::Free
            {
                return Err("new voyage lost or duplicated the saved prize".into());
            }
            // Include both the first (aft) mount and the central tally.
            let rack = flagship::GALLERY;
            let focus = rack.center - p(0., rack.half.z * 0.5);
            (
                flagship::origin(next) + focus,
                harbor::DECK + rack.top * 0.55,
            )
        }
        _ => unreachable!(),
    };
    if pose != "chest" && !flagship::aboard(game.map().seed, game.view().players[0].body.pos) {
        return Err("the observer is off the home ship".into());
    }
    look(&mut game, target, height);
    if night {
        // Matched lighting study only. Perform the entire voyage first.
        game = game.into_fixture();
        game.fixture_light(NIGHT + 120);
        evidence["light_fixture"] = json!("night");
    }
    Ok((game, evidence))
}
