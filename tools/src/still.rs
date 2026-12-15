//! Input pre-roll builds a real checkpoint for a stable daylight / lantern comparison.
use super::*;
#[path = "visibility.rs"]
mod visibility;

// Pick the high point in the last hundred metres of the actual approach.
// The final track can turn back, so measure arc length, not world Z.
fn approach_points(seed: u64, road: &[P]) -> (P, P) {
    let mut last = *road.last().unwrap();
    let mut crest = last;
    let mut home = last;
    let mut distance = 0.;
    let level = |q: P| wire::region::height(seed, q.x, q.z);
    for &q in road.iter().rev().skip(1) {
        distance += last.dist(q);
        last = q;
        if distance >= 100. {
            break;
        }
        if distance <= 32. {
            home = q;
        }
        if level(q) > level(crest) {
            crest = q;
        }
    }
    (crest, home)
}

// Off-road studies have no route pre-roll. Measure the nearest dry footing
// to the named piece of land, never pick a pose by its rendered appearance.
fn footing(seed: u64, view: &str) -> Option<(P, P)> {
    let site = wire::haven::site(seed);
    let (anchor, target) = match view {
        "farm" => (site.farm - p(0., 8.), site.farm),
        "pond" => (site.pond - p(0., site.radius + 2.), site.pond),
        "forest" => (site.forest, site.plain),
        "plain" => (site.plain, site.forest),
        _ => return None,
    };
    let accepts = |q: P| match view {
        "farm" => site.field(q) && q.dist(target) >= 4.,
        "pond" => (q.dist(target) - site.radius).abs() < 6.,
        "forest" => site.forest(q) >= 0.8,
        _ => site.plain(q) >= 0.8,
    };
    let height = |q: P| wire::region::height(seed, q.x, q.z);
    let dry = |q: P| scenario::country::dry(seed, q) && !wire::valley::works(seed, q);
    for ring in 0..=24_i32 {
        let standing = (-ring..=ring)
            .flat_map(|x| (-ring..=ring).map(move |z| (x, z)))
            .filter(|(x, z)| x.abs().max(z.abs()) == ring)
            .map(|(x, z)| anchor + p(x as f32, z as f32))
            .filter(|&q| {
                accepts(q)
                    && dry(q)
                    && wire::grove::DIRECTIONS.iter().all(|&dir| {
                        let edge = q + dir * 0.7;
                        dry(edge) && (height(edge) - height(q)).abs() < 0.32
                    })
                    && scenario::country::clear(seed, q, q, 0.7)
            })
            .min_by(|a, b| a.dist(anchor).total_cmp(&b.dist(anchor)));
        if let Some(q) = standing {
            return Some((q, target));
        }
    }
    None
}

#[test]
fn all_installed_off_road_views_have_standing_room() {
    for &seed in worlds::installed() {
        for view in ["pond", "farm", "forest", "plain"] {
            let (foot, target) =
                footing(seed, view).unwrap_or_else(|| panic!("no {view} footing on island {seed}"));
            assert!(scenario::country::dry(seed, foot) && foot.dist(target) > 0.);
            if view == "pond" {
                let site = haven::site(seed);
                assert!(!scenario::country::dry(seed, target));
                assert!(region::height(seed, foot.x, foot.z) > site.water_y);
            }
        }
    }
}

// Compare the same fractions of the path on every island. Keep the normal
// walker's gaze even if it is facing a wall when the sample is reached.
fn inner_quarters(map: &wire::Layout) -> [P; 3] {
    let mut path = scenario::route(map);
    let gate = valley::lock::site(map.seed).gate;
    let radius = valley::grid::SPAN * 0.5;
    let start = path.iter().position(|&q| q == gate.along(-radius)).unwrap();
    path[start] = gate.center;
    let end = path
        .iter()
        .rposition(|&q| q == p(0., region::WALL_START - radius))
        .unwrap();
    let passage = &path[start..=end];
    let length: f32 = passage.windows(2).map(|qs| qs[0].dist(qs[1])).sum();
    [0.25, 0.5, 0.75].map(|fraction| {
        let mut remaining = length * fraction;
        for edge in passage.windows(2) {
            let span = edge[0].dist(edge[1]);
            if remaining <= span {
                return edge[0] + (edge[1] - edge[0]).unit() * remaining;
            }
            remaining -= span;
        }
        unreachable!("incomplete first ring walk")
    })
}

#[test]
fn quarter_views_divide_the_real_unlocked_walk() {
    for &seed in worlds::installed() {
        let game = Expedition::new(seed);
        let points = inner_quarters(game.map());
        for q in points {
            assert!(scenario::country::dry(seed, q));
            assert!(valley::walls(seed).iter().all(|r| !r.contains(q, 0.5)));
        }
        assert!(points.windows(2).all(|pair| pair[0].dist(pair[1]) >= 1.));
    }
}

// Inspect a measured hitch or a sightline on the ordinary walk. Stop after
// the specified number of real inputs, without moving the observer or
// giving the scenario any information from the rendered scene.
fn walk_offset(view: &str) -> Result<Option<u32>> {
    let Some(value) = view.strip_prefix("walk") else {
        return Ok(None);
    };
    if value.is_empty() || !value.bytes().all(|b| b.is_ascii_digit()) {
        return Err("expected walk followed by a decimal tick".into());
    }
    let offset = value.parse::<u32>()?;
    if offset >= scenario::VOYAGE_TICKS {
        return Err("the requested tick is outside the review voyage".into());
    }
    Ok(Some(offset))
}

#[test]
fn review_offsets_are_explicit_bounded_inputs() {
    assert_eq!(walk_offset("road").unwrap(), None);
    assert_eq!(walk_offset("walk0").unwrap(), Some(0));
    assert_eq!(walk_offset("walk1234").unwrap(), Some(1234));
    for s in [
        "walk",
        "walk+52",
        "walk/42",
        "walk4294967296",
        &format!("walk{}", scenario::VOYAGE_TICKS),
    ] {
        assert!(walk_offset(s).is_err());
    }
}

pub fn room(seed: u64, view: &str, night: bool) -> Result<server::Room> {
    let offset = walk_offset(view)?;
    if matches!(view, "quiet" | "call") {
        return witness::room(seed, view == "call", night);
    }
    if matches!(view, "farm" | "forest" | "pond" | "plain") {
        let (origin, target) = footing(seed, view).ok_or("no supported review footing")?;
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
    let portal = wire::valley::gates(seed)[0];
    let gate = portal.center;
    let court = wire::valley::lock::site(seed);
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
    let (divide, home) = approach_points(seed, road);
    let sample = ["inner1", "inner2", "inner3"]
        .iter()
        .position(|&name| name == view)
        .map(|i| inner_quarters(game.map())[i]);
    let mut approach = visibility::Approach::default();
    let detour = matches!(view, "valley" | "oak" | "overlook")
        .then(|| scenario::detour(seed).ok_or("no safe off-trail walk on this release"))
        .transpose()?;
    for tick in 0..scenario::VOYAGE_TICKS {
        let v = game.view();
        let player = v.players[0].body;
        if view == "ridge" {
            approach.observe(seed, v);
        }
        let in_yard = v.lock.caught && wire::region::works(player.pos.x, player.pos.z);
        let (depth, side) = portal.offset(player.pos);
        let arrived = match view {
            _ if offset.is_some() => offset==Some(tick),
            "entry" | "overview" | "basin" | "plan" => true,
            "road" => player.pos.dist(road[road.len() / 3]) < 0.35,
            "valley" => detour.is_some_and(|(start, _, _)| player.pos.dist(start) < 0.24),
            "oak" => detour.is_some_and(|(_, foot, _)| player.pos.dist(foot) < 0.24 && v.players[0].pitch > 0.44),
            "overlook" => detour.is_some_and(|(_, foot, _)| player.pos.dist(foot) < 0.24 && (v.players[0].pitch - 0.09).abs() < 0.005 && forward(player.yaw).dot((gate-player.pos).unit()) > 0.999),
            "divide" => player.pos.dist(divide) < 0.4,
            "ridge" => approach.first_view.is_some(),
            "mouth" => player.pos.dist(gate) < 12. && depth < 0.,
            "maze" => (3. ..4.5).contains(&depth) && side < portal.half_width,
            "approach" => !v.lock.caught && player.pos.dist(court.gate.center-p(0.,4.)) < 0.35,
            "pressure" => v.lock.load > 68. && v.lock.lift>0.38 && v.lock.load < 80. && !v.lock.caught,
            "sled" => v.lock.ballast.pos.dist(court.ballast) > 0.9 && !v.lock.caught,
            "open" => v.lock.caught && v.lock.shortcut_lift >= 0.08,
            "beyond" => v.lock.caught && (2. ..4.).contains(&court.gate.offset(player.pos).0) && court.gate.offset(player.pos).1 < court.gate.half_width,
            "inner1" | "inner2" | "inner3" => v.lock.caught && player.pos.dist(sample.unwrap()) < 0.35,
            "spillway" => v.cargo.grip.held_by(0) && player.pos.dist(court.shortcut.center) < 6.,
            "home" => v.cargo.grip.held_by(0) && player.pos.dist(home) < 0.4,
            "edge" => player.pos.dist(site.exit) < 0.3,
            "market" | "neighbor" => player.pos.dist(market) < 0.3,
            "cloth" => player.pos.dist(site.bridge) < 4.0,
            "hollow" => in_yard && player.pos.z>= -27.,
            "crest" => in_yard && player.pos.z>= -13.,
            "trail" => in_yard && player.pos.z>= -20.,
            "crossing" => player.pos.dist(crossing) < 0.3,
            "inside" => in_yard && player.pos.z>= 11.,
            "field" => in_yard && player.pos.z >= -21.,
            "threshold" => in_yard && player.pos.z >= 1.,
            "bend" => in_yard && player.pos.z >= 14.3,
            "yard" => in_yard && player.pos.z >= 26.8,
            "mill" => {
                player.pos.dist(crossing) < 0.35 && forward(player.yaw).dot((site.wheel-player.pos).unit()) > 0.998
            }
            "cistern" => v.latched && player.pos.z < 33.,
            "cradle" => v.tick>=wire::harbor::ARRIVAL/2,
            "carry" => v.cargo.grip.held_by(0) && player.pos.z<33.,
            "lighthouse" => v.cargo.grip.held_by(0) && (0. ..3.8).contains(&depth) && side < portal.half_width,
            "payoff" => v.won,
            "return" => v.cargo.grip.held_by(0) && player.pos.dist(site.landing) < 3.,
            _ => return Err("expected walk<TICK>, entry, overview, market, cloth, crossing, mill, edge, road, valley, oak, overlook, ridge, hollow, field, trail, crest, threshold, inside, bend, yard, cistern or return".into()),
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
                "home" => Some(
                    (harbor::light_height(seed) - player.y - 1.6)
                        .atan2(player.pos.dist(harbor::beacon(seed))),
                ),
                "cradle" => Some(-0.39),
                "carry" => Some(-0.41),
                "edge" | "field" | "hollow" => Some(0.19),
                "divide" => Some(-0.14),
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
                    "divide" | "mouth" => (gate - player.pos).yaw(),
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

/// A repeatable late departure for a generated route. First walk it with
/// ordinary inputs to measure time to the outer sill on the way home.
/// Start a completely new expedition with that much daylight left. Once it
/// starts, a delay, a change in behavior or a blocked closing can still
/// strand the carrier overnight.
pub(super) fn dusk_return(seed: u64) -> Result<()> {
    let mut game = Expedition::new(seed);
    game.join(0);
    let mut walk = scenario::Walk::tour(game.map(), true);
    let portal = valley::gates(seed)[0];
    let mut inside = false;
    for t in 0..scenario::VOYAGE_TICKS {
        let v = game.view();
        let (along, side) = portal.offset(v.players[0].body.pos);
        if v.cargo.grip.held_by(0) && side < portal.half_width {
            if inside && (-1. ..0.).contains(&along) {
                let clock = DUSK.saturating_sub(t + 8 * HZ);
                let listener = TcpListener::bind("127.0.0.1:0")?;
                println!("{} {clock}", listener.local_addr()?);
                return server::serve(listener, server::Room::capture(seed, clock), None);
            }
            inside = (0. ..1.).contains(&along);
        }
        let input = (t >= scenario::SETTLE_TICKS).then(|| walk.next(v, 0));
        game.step([input, None, None, None]);
    }
    Err("the rehearsal never carried the treasure back out through the sill".into())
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
