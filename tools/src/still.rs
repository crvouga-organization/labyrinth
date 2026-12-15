//! Input pre-roll builds a real checkpoint for a stable daylight / lantern comparison.
use super::*;
pub fn room(seed: u64, view: &str, night: bool) -> Result<server::Room> {
    let mut game = Expedition::new(seed);
    game.join(0);
    let mut walk = scenario::Walk::route(game.map(), false);
    for _ in 0..2000 {
        let v = game.view();
        let player = v.players[0].body;
        let arrived = match view {
            "entry" => true,
            "bend" => walk.index == 3,
            "yard" => walk.index == 6,
            "mill" => v.latched && player.pos.z >= 43.,
            "return" => v.latched && player.pos.z < 8.,
            _ => return Err("expected entry, bend, yard, mill or return".into()),
        };
        if arrived {
            println!(
                "{}",
                json!({"pose":view,"seed":game.map().seed,"tick":v.tick,"position":player.pos,"yaw":player.yaw,"pitch":v.players[0].pitch})
            );
            game.leave(0);
            game.fixture_light(if night { NIGHT + 120 } else { 1200 });
            return Ok(server::Room::fixture(game));
        }
        if walk.done() {
            break;
        }
        game.step([Some(walk.next(v, 0)), None, None, None]);
    }
    Err(format!("unreachable pose, repeat cargo xtask still {seed} {view}").into())
}
