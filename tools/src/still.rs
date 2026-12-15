//! Input pre-roll builds a real checkpoint for a stable daylight / lantern comparison.
use super::*;
pub fn room(seed: u64, view: &str, night: bool) -> Result<server::Room> {
    let mut game = Expedition::new(seed);
    game.join(0);
    let mut walk = if view == "mill" {
        scenario::Walk::tour(game.map(), false)
    } else {
        scenario::Walk::route(game.map(), false)
    };
    for _ in 0..2800 {
        let v = game.view();
        let player = v.players[0].body;
        let arrived = match view {
            "entry" | "overview" => true,
            "edge" => player.pos.z >= -37.,
            "market" => player.pos.z>= -58.,
            "cloth" => player.pos.z>= -47.5,
            "hollow" => player.pos.z>= -27.,
            "crest" => player.pos.z>= -13.,
            "trail" => player.pos.z>= -20.,
            "crossing" => player.pos.z>= -43.,
            "inside" => player.pos.z>= 11.,
            "field" => player.pos.z >= -21.,
            "threshold" => player.pos.z >= 1.,
            "bend" => walk.index == 9,
            "yard" => walk.index == 12,
            "mill" => {
                player.pos.z >= VILLAGE_Z + 6.0 && forward(player.yaw).x < -0.83
            }
            "cistern" => v.latched && player.pos.z < 33.,
            "return" => v.latched && player.pos.z < VILLAGE_Z - 2.,
            _ => return Err("expected entry, overview, market, cloth, crossing, mill, edge, hollow, field, trail, crest, threshold, inside, bend, yard, cistern or return".into()),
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
        let mut input = walk.next(v, 0);
        match view {
            "edge" | "field" | "hollow" => input.pitch = 0.19,
            "crest" => input.pitch = 0.27,
            "market" | "crossing" => input.pitch = -0.18,
            "cloth" => input.pitch = 0.15,
            "trail" => input.pitch = -0.8,
            "inside" => input.pitch = 0.085,
            "threshold" => input.pitch = 0.31,
            _ => (),
        }
        game.step([Some(input), None, None, None]);
    }
    Err(format!("unreachable pose, repeat cargo xtask still {seed} {view}").into())
}
