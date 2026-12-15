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

    let mut scene = Expedition::new(seed);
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
