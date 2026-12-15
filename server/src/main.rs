use std::{env, io::Write, net::TcpListener, path::PathBuf};
fn main() -> wire::Result<()> {
    let mut a = env::args().skip(1);
    let bind = a.next().unwrap_or_else(|| "127.0.0.1:0".into());
    let seed = a.next().unwrap_or_else(|| "7".into()).parse()?;
    let save = a.next().filter(|s| s != "-").map(PathBuf::from);
    let metrics = a.next().map(PathBuf::from);
    if env::var_os("LABYRINTH_STORE").is_none() && save.is_none() {
        wire::worlds::try_slot(seed)?;
    }
    let room = match (env::var_os("LABYRINTH_STORE"), save, a.next().as_deref()) {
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
        (None, None, Some("home")) => server::Room::capture(seed, wire::DUSK - 193 * wire::HZ),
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
        (None, path, _) => server::Room::open(seed, path)?,
    };
    let listener = TcpListener::bind(bind)?;
    println!("{}", listener.local_addr()?);
    std::io::stdout().flush()?;
    server::serve(listener, room, metrics.as_deref())
}
