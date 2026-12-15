//! A stationary visitor from dawn. Find work by its effect on the crop
//! or the manger, then replay the same visit from before the transfer.
use super::*;
use std::collections::VecDeque;

const LEAD: u64 = 7 * HZ as u64;

fn distance(q: P, a: P, b: P) -> f32 {
    let d = b - a;
    q.dist(a + d * ((q - a).dot(d) / d.dot(d).max(f32::EPSILON)).clamp(0., 1.))
}

fn footing(seed: u64, fold: bool) -> Result<(P, P)> {
    let farm = husbandry::site(seed);
    let rack = stock::manger(farm.shelter, farm.outward);
    let posts = stock::posts(farm.shelter, farm.outward);
    let (work, product, preferred) = if fold {
        let right = (rack - farm.shelter).unit();
        (farm.shelter, rack, farm.outward * 3.5 - right)
    } else {
        let across = p(farm.crop_side, 0.);
        let along = (farm.rows[2] - farm.rows[1]).unit();
        (
            farm.rows[1],
            farm.rows[1] + across * 0.55,
            along * 3.5 - across * (husbandry::PASSING_WIDTH - 0.5),
        )
    };
    // Stand to one side of the traffic on a certified farm cell. Both
    // hands and product must be visible past the posts of the open shed.
    let mut points: Vec<_> = (-9..=9)
        .flat_map(|x| (-9..=9).map(move |z| p(x as f32, z as f32) * husbandry::format::STEP))
        .filter(|d| (3.0..=4.5).contains(&d.len()))
        .collect();
    points.sort_by(|a, b| a.dist(preferred).total_cmp(&b.dist(preferred)));
    let dry = |q: P| scenario::country::dry(seed, q) && !valley::works(seed, q);
    let q = points.into_iter().map(|d| work + d).find(|&q| {
        farm.clear(q)
            && dry(q)
            && farm.graze.iter().all(|&g| g.dist(q) > 1.7)
            && farm
                .segments()
                .all(|(a, b)| distance(q, a, b) > husbandry::BYPASS)
            && posts.iter().all(|&post| {
                distance(post, q, work).min(distance(post, q, product)) > stock::POST_RADIUS + 0.28
            })
            && grove::DIRECTIONS.iter().all(|&d| {
                let edge = q + d * 0.6;
                dry(edge) && (port::floor(seed, edge) - port::floor(seed, q)).abs() < 0.32
            })
            && scenario::country::clear(seed, q, work, 0.4)
    });
    Ok((
        q.ok_or_else(|| format!("no safe observer footing near {work:?} on {seed}"))?,
        product,
    ))
}

pub(super) fn visit(
    seed: u64,
    fold: bool,
    film: bool,
    night: bool,
) -> Result<(Expedition, serde_json::Value)> {
    let (foot, product) = footing(seed, fold)?;
    let farmer = husbandry::site(seed).farmer;
    let deserted = commerce::site(seed).abandoned;
    let mut scene = Expedition::fixture_at(seed, 0, foot, (product - foot).yaw());
    scene.join(0);
    let mut saves = VecDeque::new();
    for _ in 0..DAY {
        let v = scene.view();
        if v.players[0].life != Life::Awake || v.players[0].body.pos.dist(foot) > 0.18 {
            return Err(format!("farm observer displaced on {seed} at tick {}", v.tick).into());
        }
        if night || deserted {
            // Keep absence visible. Never invent a farmer in an empty
            // village or move daytime work into a lantern comparison.
            if v.clock >= if night { NIGHT + 120 } else { 1200 } {
                look(&mut scene, product, port::floor(seed, product) + 0.8);
                return Ok((scene, json!({"abandoned":deserted,"night":night})));
            }
            scene.step([None; MAX]);
            continue;
        }
        if v.clock >= DUSK {
            break;
        }
        if v.tick.is_multiple_of(LEAD) {
            if saves.len() == 2 {
                saves.pop_front();
            }
            saves.push_back((v.tick, scene.checkpoint()));
        }
        let crop = v.crop;
        let grams = scene.fodder_grams();
        let load = scene.residents()[farmer].load_kg;
        scene.step([None; MAX]);
        let v = scene.view();
        let changed = if fold {
            grams == 0 && scene.fodder_grams() > 0
        } else {
            v.crop < crop
        };
        if !changed {
            continue;
        }
        let worker = scene.residents()[farmer];
        let body = worker.body;
        if worker.job != Job::Tend
            || !body.alive
            || body.pos.dist(product) > 1.55
            || !scene.map().visible(v.players[0].body.pos, body.pos, v, 1.2)
            || (fold && worker.load_kg >= load)
        {
            return Err(format!("unwitnessed farm transfer on {seed} at tick {}", v.tick).into());
        }
        let event = v.tick;
        // Leave one tick for the visitor to turn. The still freezes on
        // the first changed value. Film keeps the walk into the worksite.
        let offset = if film { LEAD } else { PHOTO_TICKS };
        let start = event
            .checked_sub(offset + 1)
            .ok_or("insufficient farm pre-roll")?;
        let (tick, bytes) = saves
            .into_iter()
            .rev()
            .find(|(t, _)| *t <= start)
            .ok_or("missing farm checkpoint")?;
        let mut replay = Expedition::restore(&bytes)?;
        for _ in tick..start {
            replay.step([None; MAX]);
        }
        let mark = replay.checkpoint();
        for _ in start..event {
            replay.step([None; MAX]);
        }
        let hash = scene.hash();
        if replay.hash() != hash {
            return Err(format!("farm replay diverged on island {seed}, tick {event}").into());
        }
        let mut game = Expedition::restore(&mark)?;
        look(&mut game, body.pos * 0.7 + product * 0.3, body.y + 0.93);
        return Ok((
            game,
            json!({
                "resident":farmer, "event_tick":event, "event_hash":hash,
                "worker":body.pos, "product":product, "load_kg":[load,worker.load_kg],
                "crop":[crop,v.crop], "fodder_grams":[grams,scene.fodder_grams()]
            }),
        ));
    }
    let activity = if fold { "manger delivery" } else { "cut" };
    Err(format!("no {activity} by farmer {farmer} before dusk on island {seed}").into())
}

#[test]
fn both_farm_visitors_have_surveyed_footing() -> Result<()> {
    for &seed in worlds::installed() {
        for fold in [false, true] {
            let (foot, _) = footing(seed, fold)?;
            assert!(husbandry::site(seed).clear(foot));
            assert!(scenario::country::dry(seed, foot));
        }
    }
    Ok(())
}
