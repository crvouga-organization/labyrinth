//! Match the public checkpoint experiment in sim/tests/life.rs. Only the
//! action changes. The photo client holds the replicated view at tick 81.
use serde_json::json;
use sim::Expedition;
use wire::*;

pub(super) fn room(seed: u64, call: bool, night: bool) -> Result<server::Room> {
    let pose = if call { "call" } else { "quiet" };
    if night {
        return Err(format!(
            "Residents retire at dusk. Use cargo xtask still {seed} {pose} day to observe work."
        )
        .into());
    }

    let mut scene = Expedition::fixture_at(seed,0,START,0.31);
    scene.join(0);
    for _ in 0..66 {
        scene.step([None; MAX]);
    }
    let mut game = Expedition::restore(&scene.checkpoint())?;
    let player = game.view().players[0];
    let gardener = game.residents()[0];
    if gardener.job != Job::Tend {
        return Err(
            "No garden work at tick 66. Check cargo test -p sim --test life -- --nocapture".into(),
        );
    }
    let delta = gardener.body.pos - player.body.pos;
    let input = Input {
        seq: player.ack + 1,
        yaw: delta.yaw(),
        pitch: (gardener.body.y + 0.95 - (player.body.y + 1.6)).atan2(delta.len()),
        action: if call { Action::Call } else { Action::None },
        ..Input::default()
    };
    game.step([Some(input), None, None, None]);
    let expected = if call { Job::Startled } else { Job::Tend };
    if game.residents()[0].job != expected {
        return Err(format!(
            "Expected {expected:?} for {pose}. Check cargo test -p sim --test life -- --nocapture"
        )
        .into());
    }
    println!(
        "{}",
        json!({
            "pose": pose, "seed": game.map().seed, "checkpoint": scene.view().tick,
            "checkpoint_hash": scene.hash(), "tick": game.view().tick, "resident": gardener.id,
            "position": player.body.pos, "yaw": input.yaw, "pitch": input.pitch,
        })
    );
    game.leave(0);
    Ok(server::Room::fixture(game))
}

/// Re-run the same walk when a capture machine cannot keep a five-minute
/// video job alive. The resumed client only observes. No resident overrides.
pub(super) fn watch_from(seed: u64, seconds: u32) -> Result<()> {
    if !(10..=310).contains(&seconds) {
        return Err("choose a market start between 10 and 310 seconds".into());
    }
    let mut scene = Expedition::new(seed);
    scene.join(0);
    let mut walk = scenario::Walk::watch(false);
    let mut pose = None;
    let mut save = None;
    for tick in 0..316 * HZ {
        if tick == seconds * HZ {
            save = Some(scene.checkpoint());
        }
        let player = scene.view().players[0];
        let mut input = Input {
            seq: player.ack + 1,
            yaw: player.body.yaw,
            pitch: player.pitch,
            ..Input::default()
        };
        if tick >= scenario::SETTLE_TICKS && !walk.done() {
            input = walk.next(scene.view(), 0);
        }
        scene.step([Some(input), None, None, None]);
        if tick >= 10 * HZ {
            let p = scene.view().players[0];
            let current = [p.body.pos.x, p.body.pos.z, p.body.yaw, p.pitch];
            let first = *pose.get_or_insert(current);
            if !walk.done()
                || first
                    .iter()
                    .zip(current)
                    .any(|(a, b)| (a - b).abs() > 0.001)
            {
                return Err(format!("market observer moved at tick {tick}").into());
            }
        }
    }
    eprintln!(
        "verified stationary market observer for 306 s at {pose:?}, final state {}",
        scene.hash()
    );
    let mut resumed = Expedition::restore(&save.ok_or("missing watch checkpoint")?)?;
    resumed.leave(0);
    let listener = std::net::TcpListener::bind("127.0.0.1:0")?;
    println!("{}", listener.local_addr()?);
    server::serve(listener, server::Room::fixture(resumed), None)
}
