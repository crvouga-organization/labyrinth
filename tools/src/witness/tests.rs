//! Long headless checks. Leave LAB_WITNESS_SEED unset to check every
//! installed world, including deserted ports and one-island charts.
use super::*;

fn islands() -> Result<Vec<u64>> {
    if let Ok(id) = std::env::var("LAB_WITNESS_SEED") {
        let seed = id.parse()?;
        worlds::try_slot(seed)?;
        return Ok(vec![seed]);
    }
    Ok(worlds::installed().to_vec())
}

#[test]
#[ignore = "advance real no-input visits from dawn"]
fn first_transfer_survives_the_viewer_joining() -> Result<()> {
    for seed in islands()? {
        for fold in [false, true] {
            let (scene, report) = farm::visit(seed, fold, true, false)?;
            let mut game = scene.into_fixture();
            game.join(0);
            let position = game.view().players[0].body.pos;
            if commerce::site(seed).abandoned {
                assert_eq!(report["abandoned"], true);
                assert!(game.residents().iter().all(|r| !r.body.alive));
                continue;
            }
            let event = report["event_tick"].as_u64().unwrap();
            for _ in game.view().tick..event {
                let crop = game.view().crop;
                let grams = game.fodder_grams();
                game.step([None; MAX]);
                let v = game.view();
                assert!(v.players[0].body.pos.dist(position) < 0.18);
                let transfer = if fold {
                    grams == 0 && game.fodder_grams() > 0
                } else {
                    v.crop < crop
                };
                assert_eq!(transfer, v.tick == event, "{seed} fold={fold} {report}");
            }
            assert_eq!(game.view().tick, event);
            println!("world {seed} {report}");
        }
    }
    Ok(())
}

#[test]
#[ignore = "walk through the coffer and the entire loaded return"]
fn a_resumed_lift_and_the_next_voyage_retain_the_right_prize() -> Result<()> {
    for seed in islands()? {
        let (empty, _) = ship::visit(seed, "cradle", false, false)?;
        assert_eq!(empty.view().hold.count(), 0);
        let (chest, report) = ship::visit(seed, "chest", true, false)?;
        let mut game = chest.into_fixture();
        game.join(0);
        let step = report["step"].as_u64().unwrap() as usize;
        let mut walk = scenario::Walk::resume_return(game.map(), step, game.view());
        for tick in 0..scenario::SETTLE_TICKS + 4 * HZ {
            let input = (tick >= scenario::SETTLE_TICKS).then(|| walk.next(game.view(), 0));
            game.step([input, None, None, None]);
            if game.view().cargo.grip.held_by(0) {
                break;
            }
        }
        let v = game.view();
        assert!(
            v.crossing.open() && v.found && v.cargo.grip.held_by(0),
            "{seed}"
        );
        assert_eq!(v.hold.count(), 0);
        let (next, report) = ship::visit(seed, "hold", false, false)?;
        assert_eq!(next.view().hold.recent().collect::<Vec<_>>(), [seed]);
        assert_eq!(next.map().seed, worlds::next(seed, 0));
        println!("world {seed} {report}");
    }
    Ok(())
}
