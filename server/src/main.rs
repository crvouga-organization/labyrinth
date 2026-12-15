use std::{env, io::Write, net::TcpListener, path::PathBuf};
fn main() -> wire::Result<()> {
    let mut a = env::args().skip(1);
    let bind = a.next().unwrap_or_else(|| "127.0.0.1:0".into());
    let seed = a.next().unwrap_or_else(|| "7".into()).parse()?;
    let save = a.next().filter(|s| s != "-").map(PathBuf::from);
    let metrics = a.next().map(PathBuf::from);
    let room = match (env::var_os("LABYRINTH_STORE"), save, a.next().as_deref()) {
        (Some(url), None, None) => {
            server::Room::hosted(seed, url.to_str().ok_or("invalid private store URL")?)?
        }
        (Some(_), _, _) => {
            return Err("LABYRINTH_STORE cannot be mixed with a local save or capture".into());
        }
        (None, None, Some("home")) => server::Room::capture(seed, wire::DUSK - 193 * wire::HZ),
        (None, None, Some("night")) => server::Room::capture(seed, wire::NIGHT + 120),
        (None, None, Some("dusk")) => server::Room::capture(seed, wire::DUSK - 200),
        (None, path, _) => server::Room::open(seed, path)?,
    };
    let listener = TcpListener::bind(bind)?;
    println!("{}", listener.local_addr()?);
    std::io::stdout().flush()?;
    server::serve(listener, room, metrics.as_deref())
}
