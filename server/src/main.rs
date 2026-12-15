use std::{
    env,
    io::{Read, Write},
    net::TcpListener,
    path::PathBuf,
};

// Installed launchers, including those starting their first update, pass
// entropy for a fresh solo game. Tools using the same shutdown pipe can
// request an exact ID. Room::open always restores an existing save first.
fn local_seed(input: u64, desktop_pipe: bool, exact_id: bool) -> u64 {
    if desktop_pipe && !exact_id {
        wire::worlds::choose(input)
    } else {
        input
    }
}

fn main() -> wire::Result<()> {
    if env::args_os().nth(1).as_deref() == Some(std::ffi::OsStr::new("--chart-signature")) {
        if env::args_os().len() != 2 {
            return Err("Expected --chart-signature and a chart on stdin".into());
        }
        let mut bytes = Vec::new();
        std::io::stdin()
            .take(wire::chart::MAX_BYTES as u64 + 1)
            .read_to_end(&mut bytes)?;
        let chart = wire::chart::Chart::decode(&bytes)?;
        let mut out = std::io::stdout().lock();
        for word in chart.signature() {
            out.write_all(&word.to_le_bytes())?;
        }
        return Ok(());
    }
    if env::args_os().nth(1).as_deref() == Some(std::ffi::OsStr::new("--survey-world")) {
        return cartography::survey(env::args().skip(2)).map_err(Into::into);
    }
    if env::args_os().nth(1).as_deref() == Some(std::ffi::OsStr::new("--create-world")) {
        let mut args = env::args_os().skip(2);
        let seed = args
            .next()
            .and_then(|s| s.into_string().ok())
            .ok_or("Missing seed")?
            .parse::<u64>()?;
        let dir = PathBuf::from(args.next().ok_or("Missing destination")?);
        if args.next().is_some() {
            return Err("Expected --create-world SEED DIRECTORY".into());
        }
        return cartography::create(seed, &dir, || {
            server::Room::verify_chart().map_err(|e| e.to_string())
        })
        .map_err(Into::into);
    }
    let hosted_seed = env::var_os("LABYRINTH_SEED");
    if hosted_seed.is_some() {
        if env::var_os("LABYRINTH_STORE").is_none()
            || env::var_os("LAB_ISLAND").is_some()
            || env::var_os("LAB_CONTENT").is_some()
        {
            return Err("A hosted seed needs its own private store".into());
        }
    } else {
        wire::chart::active()?;
    }
    let mut a = env::args().skip(1);
    let bind = a.next().unwrap_or_else(|| "127.0.0.1:0".into());
    if bind == "--check-build" {
        let stamp = option_env!("LAB_SERVER_BUILD").ok_or("unstamped server")?;
        return (a.next().as_deref() == Some(stamp))
            .then_some(())
            .ok_or_else(|| "different server build".into());
    }
    let seed = a.next().unwrap_or_else(|| "7".into()).parse()?;
    let save = a.next().filter(|s| s != "-").map(PathBuf::from);
    let metrics = a.next().map(PathBuf::from);
    if env::var_os("LABYRINTH_STORE").is_none() && save.is_none() {
        wire::worlds::try_slot(seed)?;
    }
    let room = match (env::var_os("LABYRINTH_STORE"), save, a.next().as_deref()) {
        (Some(url), None, None) if hosted_seed.is_some() => {
            let requested = env::var("LABYRINTH_SEED")?.parse::<u64>()?;
            server::Room::seeded(requested, url.to_str().ok_or("invalid private store URL")?)?
        }
        (Some(url), None, None) => {
            let mut bytes = [0; 8];
            getrandom::fill(&mut bytes).map_err(|_| "cannot choose a room seed")?;
            server::Room::hosted(
                wire::worlds::choose(u64::from_le_bytes(bytes)),
                url.to_str().ok_or("invalid private store URL")?,
            )?
        }
        (Some(_), _, _) => {
            return Err("LABYRINTH_STORE cannot be mixed with a local save or capture".into());
        }
        (None, None, Some("home")) => {
            return Err(
                "Use cargo xtask dusk-return SEED to time dusk from the loaded return".into(),
            );
        }
        (None, None, Some("night")) => server::Room::capture(seed, wire::NIGHT + 120),
        (None, None, Some("dusk")) => server::Room::capture(seed, wire::DUSK - 200),
        (None, None, Some("farm")) => {
            let farm = wire::haven::site(seed).farm;
            let mut game = sim::Expedition::fixture_at(
                seed,
                0,
                farm + wire::p(0., -4.4),
                wire::p(0.5 * farm.x.signum(), 4.4).yaw(),
            );
            // Pre-roll ordinary time for a stationary observer. Never mutate residents.
            game.join(0);
            for _ in 0..238 * wire::HZ {
                game.step([None; wire::MAX]);
            }
            game.leave(0);
            server::Room::fixture(game)
        }
        (None, None, Some(mode @ ("inner" | "outer" | "dawn"))) => {
            let door = wire::valley::gates(seed)[0];
            let facing = door.outward * if mode == "outer" { -1. } else { 1. };
            let clock = if mode == "dawn" {
                wire::DAY - 4 * wire::HZ
            } else {
                wire::NIGHT - 5 * wire::HZ
            };
            server::Room::fixture(sim::Expedition::fixture_at(
                seed,
                clock,
                door.center - facing * 10.,
                facing.yaw(),
            ))
        }
        (None, path, _) => {
            let seed = local_seed(
                seed,
                path.is_some() && env::var("LAB_DESKTOP_PIPE").as_deref() == Ok("1"),
                env::var("LAB_DESKTOP_WORLD_ID").as_deref() == Ok("1"),
            );
            server::Room::open(seed, path)?
        }
    };
    let listener = TcpListener::bind(bind)?;
    println!("{}", listener.local_addr()?);
    std::io::stdout().flush()?;
    server::serve(listener, room, metrics.as_deref())
}

#[cfg(test)]
mod tests {
    use super::local_seed;
    use wire::worlds;

    #[test]
    fn only_the_solo_launcher_supplies_entropy() {
        for input in [0, 7, 32, 33, u64::MAX] {
            assert_eq!(local_seed(input, true, false), worlds::choose(input));
            assert_eq!(local_seed(input, true, true), input);
            assert_eq!(local_seed(input, false, false), input);
        }
        let last = *worlds::installed().last().unwrap();
        assert_eq!(local_seed(u64::MAX, true, false), last);
        assert_eq!(local_seed(last, true, true), last);
    }
}
