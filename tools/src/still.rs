//! Input pre-roll builds a real checkpoint for a stable daylight / lantern comparison.
use super::*;
pub fn room(seed: u64, view: &str, night: bool) -> Result<server::Room> {
    if matches!(view, "quiet" | "call") {
        return witness::room(seed, view == "call", night);
    }
    if matches!(view, "farm" | "forest" | "pond" | "plain") {
        let site = wire::haven::site(seed);
        let (origin, target) = match view {
            "farm" => (
                site.farm + p(0., -8.),
                site.farm + p(0.5 * site.farm.x.signum(), 0.),
            ),
            "pond" => (site.pond + p(0., -site.radius - 2.), site.pond),
            "forest" => {
                // Aim down the longest clear view from a walkable forest
                // floor. Keep the exact same stands as ordinary play.
                let center = site.forest;
                let (x, z) = wire::region::key(center);
                let trunks: Vec<_> = (-1..=1)
                    .flat_map(|i| {
                        (-1..=1).flat_map(move |j| wire::region::trees(seed, (x + i, z + j)))
                    })
                    .collect();
                let mut best = 0.;
                let mut pose = (center, center + p(0., 1.));
                for i in -3..=3 {
                    for j in -3..=3 {
                        let q = center + p(i as f32 * 2., j as f32 * 2.);
                        for heading in 0..16 {
                            let delta = forward(heading as f32 * std::f32::consts::TAU / 16.);
                            let width = trunks
                                .iter()
                                .map(|t| {
                                    let u = (t.pos - q).dot(delta).clamp(0., 14.);
                                    (q + delta * u).dist(t.pos) - t.radius()
                                })
                                .fold(12., f32::min);
                            if width > best {
                                best = width;
                                pose = (q, q + delta * 14.);
                            }
                        }
                    }
                }
                pose
            }
            _ => (site.plain, site.forest),
        };
        let clock = if night { NIGHT + 120 } else { 1200 };
        let game = Expedition::fixture_at(seed, clock, origin, (target - origin).yaw());
        println!(
            "{}",
            json!({"pose":view,"seed":seed,"position":origin,"yaw":(target-origin).yaw(),"tick":clock})
        );
        return Ok(server::Room::fixture(game));
    }
    let mut game = Expedition::new(seed);
    game.join(0);
    let mut walk = if matches!(view, "oak" | "overlook" | "valley") {
        scenario::Walk::excursion(game.map(), true)
    } else if view == "mill" {
        scenario::Walk::tour(game.map(), false)
    } else {
        scenario::Walk::route(game.map(), false)
    };
    for _ in 0..9000 {
        let v = game.view();
        let player = v.players[0].body;
        let arrived = match view {
            "entry" | "overview" | "basin" => true,
            "road"=>player.pos.z>=-276.,
            "valley"=>player.pos.z >= -246.2 && forward(player.yaw).x>0.845,
            "oak"=>player.pos.x>41.84 && v.players[0].pitch>0.44,
            "overlook"=>player.pos.x>41.84 && forward(player.yaw).x < -0.17,
            "ridge"=>player.pos.z>= -121.,
            "edge" => player.pos.z >= -37.-COUNTRY,
            "market" => player.pos.z>= -58.-COUNTRY,
            "cloth" => player.pos.z>= -47.5-COUNTRY,
            "hollow" => player.pos.z>= -27.,
            "crest" => player.pos.z>= -13.,
            "trail" => player.pos.z>= -20.,
            "crossing" => player.pos.z>= -43.-COUNTRY,
            "inside" => player.pos.z>= 11.,
            "field" => player.pos.z >= -21.,
            "threshold" => player.pos.z >= 1.,
            "bend" => walk.index == game.map().route().len()-3,
            "yard" => walk.index == game.map().route().len(),
            "mill" => {
                player.pos.z >= VILLAGE_Z + 6.0 && forward(player.yaw).x < -0.83
            }
            "cistern" => v.latched && player.pos.z < 33.,
            "cradle" => v.tick>=wire::harbor::ARRIVAL/2,
            "carry" => v.cargo.grip.held_by(0) && player.pos.z<33.,
            "lighthouse" => v.cargo.grip.held_by(0) && player.pos.z<wire::valley::PORTALS[0].center.z+9.,
            "payoff" => v.won,
            "return" => v.latched && player.pos.z < VILLAGE_Z - 2.,
            _ => return Err("expected entry, overview, market, cloth, crossing, mill, edge, road, valley, oak, overlook, ridge, hollow, field, trail, crest, threshold, inside, bend, yard, cistern or return".into()),
        };
        if arrived {
            println!(
                "{}",
                json!({"pose":view,"seed":game.map().seed,"tick":v.tick,"position":player.pos,"yaw":player.yaw,"pitch":v.players[0].pitch})
            );
            game.fixture_light(if night { NIGHT + 120 } else { 1200 });
            return Ok(server::Room::fixture(game.into_fixture()));
        }
        if walk.done() {
            break;
        }
        let mut input = walk.next(v, 0);
        match view {
            "cradle" => input.pitch=-0.39,
            "carry" => input.pitch=-0.41,
            "edge" | "field" | "hollow" => input.pitch = 0.19,
            "road" | "ridge" => {
                input.pitch = 0.035;
            }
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

pub(super) fn last_turn(seed: u64) -> Result<()> {
    // Keep the last two samples of a complete, normal expedition.
    // Restore the older one so a reviewer can see the final approach
    // without waiting through a full recording on every iteration.
    let mut game = Expedition::new(seed);
    game.join(0);
    let mut walk = scenario::Walk::route(game.map(),false);
    let mut samples = std::collections::VecDeque::new();
    for tick in 0..DAY {
        if game.view().won {
            break;
        }
        if tick % (12 * HZ) == 0 {
            if samples.len() == 2 {
                samples.pop_front();
            }
            samples.push_back((game.checkpoint(), walk.index));
        }
        let input = walk.next(game.view(), 0);
        game.step([Some(input), None, None, None]);
    }
    if !game.view().won {
        return Err("full return failed before capture".into());
    }
    let (bytes, index) = samples.pop_front().ok_or("no progress")?;
    let resumed = Expedition::restore(&bytes)?.into_fixture();
    let listener = TcpListener::bind("127.0.0.1:0")?;
    println!("{} {index} {}", listener.local_addr()?, resumed.view().tick);
    server::serve(listener, server::Room::fixture(resumed), None)?;
    Ok(())
}
