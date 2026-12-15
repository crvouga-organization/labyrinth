//! Match the public checkpoint experiment in sim/tests/life.rs. Only the
//! action changes. Capture times follow a locally observed arrival.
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

    let streets = lanes::streets(seed);
    let site = streets.destination(lanes::MARKET);
    let lookout = site + (inlet::site(seed).market - site).unit() * 0.24;
    let mut scene = Expedition::fixture_at(seed, 0, lookout, 0.31);
    scene.join(0);
    let mut unloading = None;
    for _ in 0..120 * HZ {
        let prior = scene.residents();
        scene.step([None; MAX]);
        let eye = scene.view().players[0].body.pos;
        unloading = scene.residents().into_iter().enumerate().find(|(i, r)| {
            let away = (r.body.pos - eye).unit();
            r.job == Job::Tend
                && prior[*i].job == Job::Walk
                && r.load_kg > 0
                && r.body.pos.dist(eye) < 2.2
                && streets.clear(r.body.pos + away * 0.64)
        });
        if unloading.is_some() {
            break;
        }
    }
    let (index, carrier) = unloading.ok_or(
        "No unloading carrier within two minutes. Run cargo test -p sim --test life -- --nocapture",
    )?;
    let mut game = Expedition::restore(&scene.checkpoint())?;
    let player = game.view().players[0];
    let delta = carrier.body.pos - player.body.pos;
    let input = Input {
        seq: player.ack + 1,
        yaw: delta.yaw(),
        pitch: (carrier.body.y + 1.3 - (player.body.y + 1.6)).atan2(delta.len()),
        action: if call { Action::Call } else { Action::None },
        ..Input::default()
    };
    game.step([Some(input), None, None, None]);
    let expected = if call { Job::Startled } else { Job::Tend };
    if game.residents()[index].job != expected {
        return Err(format!(
            "Expected {expected:?} for {pose}. Check cargo test -p sim --test life -- --nocapture"
        )
        .into());
    }
    println!(
        "{}",
        json!({
            "pose": pose, "seed": game.map().seed, "checkpoint": scene.view().tick,
            "checkpoint_hash": scene.hash(), "tick": game.view().tick, "resident": carrier.id,
            "position": player.body.pos, "yaw": input.yaw, "pitch": input.pitch,
        })
    );
    Ok(server::Room::fixture(game.into_fixture()))
}

/// Re-run the same walk when a capture machine cannot keep a five-minute
/// video job alive. The resumed client only observes. No resident overrides.
pub(super) fn watch_from(seed: u64, seconds: u32) -> Result<()> {
    const WATCH_START: u32 = 32;
    if !(WATCH_START..=WATCH_START + 300).contains(&seconds) {
        return Err("choose a market start between 32 and 332 seconds".into());
    }
    let mut scene = Expedition::new(seed);
    scene.join(0);
    let mut walk = scenario::Walk::watch(scene.map(), false);
    let mut pose = None;
    let mut save = None;
    for tick in 0..(WATCH_START + 300) * HZ {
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
        if tick >= WATCH_START * HZ {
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
        "verified stationary market observer for 300 s at {pose:?}, final state {}",
        scene.hash()
    );
    let mut resumed = Expedition::restore(&save.ok_or("missing watch checkpoint")?)?;
    resumed.leave(0);
    let listener = std::net::TcpListener::bind("127.0.0.1:0")?;
    println!("{}", listener.local_addr()?);
    server::serve(listener, server::Room::fixture(resumed), None)
}
