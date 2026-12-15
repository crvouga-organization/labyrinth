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
    let gate = wire::valley::gates(seed)[0].center;
    let court = wire::valley::lock::site(seed);
    let divide = wire::valley::divide(seed);
    let site = inlet::site(seed);
    let street = terrain::town::route(seed);
    let stop = |point: P| {
        *street
            .iter()
            .min_by(|a, b| a.dist(point).total_cmp(&b.dist(point)))
            .expect("town route from the landing")
    };
    let market = stop(site.market);
    let crossing = stop(site.bridge);
    let road = tracks::road(seed);
    let detour = matches!(view, "valley" | "oak" | "overlook")
        .then(|| scenario::detour(seed).ok_or("no safe off-trail walk on this release"))
        .transpose()?;
    for _ in 0..scenario::VOYAGE_TICKS {
        let v = game.view();
        let player = v.players[0].body;
        let arrived = match view {
            "entry" | "overview" | "basin" | "plan" => true,
            "road" => player.pos.dist(road[road.len() / 3]) < 0.35,
            "valley" => detour.is_some_and(|(start, _, _)| player.pos.dist(start) < 0.24),
            "oak" => detour.is_some_and(|(_, foot, _)| player.pos.dist(foot) < 0.24 && v.players[0].pitch > 0.44),
            "overlook" => detour.is_some_and(|(_, foot, _)| player.pos.dist(foot) < 0.24 && (v.players[0].pitch - 0.09).abs() < 0.005 && forward(player.yaw).dot((gate-player.pos).unit()) > 0.999),
            "divide" => player.pos.z >= divide + 1.,
            "ridge" => player.pos.z >= divide + 12.,
            "mouth" => player.pos.z >= gate.z - 12.,
            "maze" => player.pos.z >= gate.z + 3.,
            "approach" => !v.lock.caught && player.pos.dist(court.gate.center-p(0.,4.)) < 0.35,
            "pressure" => v.lock.load > 68. && v.lock.lift>0.38 && v.lock.load < 80. && !v.lock.caught,
            "sled" => v.lock.ballast.pos.dist(court.ballast) > 0.9 && !v.lock.caught,
            "open" => v.lock.caught && v.lock.shortcut_lift >= 0.08,
            "beyond" => v.lock.caught && player.pos.z > court.gate.center.z + 2.,
            "spillway" => v.cargo.grip.held_by(0) && player.pos.dist(court.shortcut.center) < 6.,
            "home" => v.cargo.grip.held_by(0) && player.pos.z < divide - 9.,
            "edge" => player.pos.dist(site.exit) < 0.3,
            "market" | "neighbor" => player.pos.dist(market) < 0.3,
            "cloth" => player.pos.dist(site.bridge) < 4.0,
            "hollow" => player.pos.z>= -27.,
            "crest" => player.pos.z>= -13.,
            "trail" => player.pos.z>= -20.,
            "crossing" => player.pos.dist(crossing) < 0.3,
            "inside" => player.pos.z>= 11.,
            "field" => player.pos.z >= -21.,
            "threshold" => player.pos.z >= 1.,
            "bend" => player.pos.z >= 14.3,
            "yard" => player.pos.z >= 26.8,
            "mill" => {
                player.pos.dist(crossing) < 0.35 && forward(player.yaw).dot((site.wheel-player.pos).unit()) > 0.998
            }
            "cistern" => v.latched && player.pos.z < 33.,
            "cradle" => v.tick>=wire::harbor::ARRIVAL/2,
            "carry" => v.cargo.grip.held_by(0) && player.pos.z<33.,
            "lighthouse" => v.cargo.grip.held_by(0) && player.pos.z < gate.z + 3.8,
            "payoff" => v.won,
            "return" => v.cargo.grip.held_by(0) && player.pos.dist(site.landing) < 3.,
            _ => return Err("expected entry, overview, market, cloth, crossing, mill, edge, road, valley, oak, overlook, ridge, hollow, field, trail, crest, threshold, inside, bend, yard, cistern or return".into()),
        };
        if arrived {
            if view == "neighbor" {
                let head = game
                    .residents()
                    .into_iter()
                    .enumerate()
                    .filter(|(_, r)| {
                        r.body.alive && game.map().visible(player.pos, r.body.pos, v, 1.32)
                    })
                    .min_by(|(_, a), (_, b)| {
                        let framing = |pos: wire::P| (pos.dist(player.pos) - 2.35).abs();
                        framing(a.body.pos).total_cmp(&framing(b.body.pos))
                    });
                if let Some((i, _)) = head {
                    for _ in 0..18 {
                        // The observer tracks the same pedestrian while the
                        // simulation keeps running. Never pose the resident.
                        let actor = game.residents()[i].body;
                        let observer = game.view().players[0].body;
                        let delta = actor.pos - observer.pos;
                        let pitch = (actor.y + 1.43 - observer.y - 1.60).atan2(delta.len());
                        let yaw = delta.yaw();
                        let seq = game.view().players[0].ack + 1;
                        game.step([
                            Some(Input {
                                seq,
                                yaw,
                                pitch,
                                ..Input::default()
                            }),
                            None,
                            None,
                            None,
                        ]);
                    }
                }
            }
            let v = game.view();
            // Change the observer's gaze only after completing the walk.
            // Steering and hand actions consume the same yaw and pitch.
            let pitch = match view {
                "approach" => Some(-0.09),
                "pressure" | "open" | "spillway" => Some(0.14),
                "sled" => Some(-0.52),
                "home" => Some(-0.17),
                "cradle" => Some(-0.39),
                "carry" => Some(-0.41),
                "edge" | "field" | "hollow" => Some(0.19),
                "divide" | "ridge" => Some(-0.14),
                "road" | "mouth" | "maze" => Some(0.035),
                "crest" => Some(0.27),
                "market" | "crossing" => Some(-0.18),
                "cloth" => Some(0.15),
                "trail" => Some(-0.8),
                "inside" => Some(0.085),
                "threshold" => Some(0.31),
                _ => None,
            };
            if let Some(pitch) = pitch {
                let yaw = match view {
                    "approach" => {
                        (court.plate * 0.41 + court.gate.center * 0.59 - player.pos).yaw()
                    }
                    "open" | "pressure" => (court.gate.center - player.pos).yaw(),
                    "spillway" => (court.shortcut.center - player.pos).yaw(),
                    "home" => (harbor::beacon(seed) - player.pos).yaw(),
                    "market" => (site.market - player.pos).yaw(),
                    "cloth" => (terrain::town::rails(seed)[0].center - player.pos).yaw(),
                    "crossing" => (site.wheel - player.pos).yaw(),
                    "divide" | "ridge" | "mouth" => (gate - player.pos).yaw(),
                    _ => player.yaw,
                };
                let gaze = Input {
                    pitch,
                    yaw,
                    seq: v.players[0].ack + 1,
                    ..Input::default()
                };
                game.step([Some(gaze), None, None, None]);
            }
            let v = game.view();
            let player = v.players[0].body;
            println!(
                "{}",
                json!({"pose":view,"seed":game.map().seed,"tick":v.tick,"position":player.pos,"yaw":player.yaw,"pitch":v.players[0].pitch})
            );
            let mut fixture = game.into_fixture();
            fixture.fixture_light(if night { NIGHT + 120 } else { 1200 });
            return Ok(server::Room::fixture(fixture));
        }
        if walk.done() {
            break;
        }
        let input = walk.next(v, 0);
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
    let mut walk = scenario::Walk::route(game.map(), false);
    let mut samples = std::collections::VecDeque::new();
    for tick in 0..scenario::VOYAGE_TICKS {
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
