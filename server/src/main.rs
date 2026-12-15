use std::{env, io::Write, net::TcpListener, path::PathBuf};
fn main() -> wire::Result<()> {
    let mut a = env::args().skip(1);
    let bind = a.next().unwrap_or_else(|| "127.0.0.1:0".into());
    let seed = a.next().unwrap_or_else(|| "7".into()).parse()?;
    let save = a.next().filter(|s| s != "-").map(PathBuf::from);
    let metrics = a.next().map(PathBuf::from);
    let listener = TcpListener::bind(bind)?;
    let room = server::Room::open(seed, save)?;
    println!("{}", listener.local_addr()?);
    std::io::stdout().flush()?;
    server::serve(listener, room, metrics.as_deref())
}
