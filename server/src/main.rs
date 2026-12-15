use std::{env, io::Write, net::TcpListener, path::PathBuf};
fn main() -> wire::Result<()> {
    let mut a = env::args().skip(1);
    let bind = a.next().unwrap_or_else(|| "127.0.0.1:0".into());
    let seed = a.next().unwrap_or_else(|| "7".into()).parse()?;
    let save = a.next().filter(|s| s != "-").map(PathBuf::from);
    let metrics = a.next().map(PathBuf::from);
    let listener = TcpListener::bind(bind)?;
    let room = match (save, a.next().as_deref()) {
        (None, Some("home")) => server::Room::capture(seed, wire::DUSK - 193 * wire::HZ),
        (None, Some("night")) => server::Room::capture(seed, wire::NIGHT + 120),
        (None, Some("dusk")) => server::Room::capture(seed, wire::DUSK - 200),
        (path, _) => server::Room::open(seed, path)?,
    };
    println!("{}", listener.local_addr()?);
    std::io::stdout().flush()?;
    server::serve(listener, room, metrics.as_deref())
}
