//! The Worker routes exactly one room per URL. Never follow an HTTP redirect
//! or put the return ticket in a URL, header, command line or error message.
use super::{Client, Socket};
use std::{
    fs::{self, DirBuilder, OpenOptions},
    io::{ErrorKind, Write},
    net::{TcpStream, ToSocketAddrs},
    path::Path,
    sync::Arc,
    time::Duration,
};
use tungstenite::{Connector, Error, HandshakeError, http::Uri, protocol::WebSocketConfig};
use wire::Result;

#[cfg(test)]
mod tests;

const USAGE: &str =
    "expected wss://HOST[:PORT]/rooms/ROOM/join with a 1–32 character lowercase room name";

fn endpoint(addr: &str) -> Result<Uri> {
    if !addr.starts_with("wss://") || addr.contains(['@', '?', '#']) {
        return Err(USAGE.into());
    }
    let uri: Uri = addr.parse().map_err(|_| USAGE)?;
    let host = uri.host().ok_or(USAGE)?;
    let name = uri
        .path()
        .strip_prefix("/rooms/")
        .and_then(|s| s.strip_suffix("/join"))
        .ok_or(USAGE)?;
    if host.is_empty()
        || !host
            .bytes()
            .all(|c| c.is_ascii_alphanumeric() || matches!(c, b'-' | b'.'))
        || (uri.authority().ok_or(USAGE)?.as_str().contains(':')
            && uri.port_u16().unwrap_or(0) == 0)
        || !(1..=32).contains(&name.len())
        || !name
            .bytes()
            .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || matches!(c, b'_' | b'-'))
    {
        return Err(USAGE.into());
    }
    Ok(uri)
}

fn dial(uri: &Uri, roots: Option<Arc<rustls::ClientConfig>>) -> Result<Socket> {
    let addr = (uri.host().ok_or(USAGE)?, uri.port_u16().unwrap_or(443));
    let stream = addr
        .to_socket_addrs()?
        .find_map(|a| TcpStream::connect_timeout(&a, Duration::from_secs(5)).ok())
        .ok_or("could not connect to room host")?;
    stream.set_nodelay(true)?;
    // The Worker may be waiting for the room container's cold start.
    stream.set_read_timeout(Some(Duration::from_secs(20)))?;
    stream.set_write_timeout(Some(Duration::from_secs(5)))?;
    let config = WebSocketConfig::default()
        .max_frame_size(Some(65536))
        .max_message_size(Some(65536));
    // tungstenite's rustls connector uses the bundled WebPKI roots and
    // verifies the requested hostname. Tests supply a private loopback CA.
    match tungstenite::client_tls_with_config(
        uri.clone(),
        stream,
        Some(config),
        roots.map(Connector::Rustls),
    ) {
        Ok((ws, _)) => Ok(Socket(ws)),
        Err(HandshakeError::Failure(Error::Http(response))) => {
            Err(match response.status().as_u16() {
                409 => "room is full".into(),
                503 => "room unavailable, retry after startup".into(),
                code => format!("room upgrade rejected with HTTP {code}").into(),
            })
        }
        Err(_) => {
            Err("secure room handshake failed, check the host and its TLS certificate".into())
        }
    }
}

pub(super) fn guest(addr: &str) -> Result<Client> {
    Client::hello(dial(&endpoint(addr)?, None)?, 0)
}

/// One independent profile per worktree and room. The headless probe uses a
/// different seat from the native player, even if both run in one checkout.
pub fn join_saved(addr: &str, profile: &str) -> Result<Client> {
    let uri = endpoint(addr)?;
    let root = std::env::var_os("LAB_STATE_DIR").unwrap_or_else(|| ".local".into());
    // Only the installed companion can export a seat. The launcher validates
    // the room, then transfers the 16 private bytes through an inherited pipe.
    let import = if profile == "player" && std::env::var_os("LAB_TICKET_STDIN").is_some() {
        if uri.authority().map(|s| s.as_str()) != Some("labyrinth.chrisvouga.dev") {
            return Err("this ticket belongs to the hosted game".into());
        }
        use std::io::Read;
        let mut bytes = [0; 16];
        std::io::stdin().read_exact(&mut bytes)?;
        Some(u128::from_le_bytes(bytes))
    } else {
        None
    };
    resume(Path::new(&root), &uri, profile, import, |token| {
        Client::hello(dial(&uri, None)?, token)
    })
}

fn private_dir(path: &Path) -> Result<()> {
    let mut builder = DirBuilder::new();
    #[cfg(unix)]
    std::os::unix::fs::DirBuilderExt::mode(&mut builder, 0o700);
    match builder.create(path) {
        Ok(()) => Ok(()),
        Err(e) if e.kind() == ErrorKind::AlreadyExists && path.symlink_metadata()?.is_dir() => {
            Ok(())
        }
        Err(e) => Err(e.into()),
    }
}

#[cfg(test)]
fn saved(
    root: &Path,
    uri: &Uri,
    profile: &str,
    join: impl FnOnce(u128) -> Result<Client>,
) -> Result<Client> {
    resume(root, uri, profile, None, join)
}

fn resume(
    root: &Path,
    uri: &Uri,
    profile: &str,
    import: Option<u128>,
    join: impl FnOnce(u128) -> Result<Client>,
) -> Result<Client> {
    if import == Some(0) {
        return Err("empty return ticket".into());
    }
    let dir = root.join("remote");
    private_dir(root)?;
    private_dir(&dir)?;
    #[cfg(unix)]
    if std::os::unix::fs::PermissionsExt::mode(&dir.metadata()?.permissions()) & 0o077 != 0 {
        return Err("make .local/remote private (chmod 700) before reconnecting".into());
    }
    let key = blake3::hash(
        format!(
            "wss://{}:{}{}\n{profile}",
            uri.host().ok_or(USAGE)?.to_ascii_lowercase(),
            uri.port_u16().unwrap_or(443),
            uri.path(),
        )
        .as_bytes(),
    );
    let path = dir.join(format!("{}.ticket", key.to_hex()));
    match path.symlink_metadata() {
        Ok(meta) => {
            if !meta.is_file() || meta.len() != 48 {
                return Err("remote ticket is not a valid private file".into());
            }
            #[cfg(unix)]
            if std::os::unix::fs::PermissionsExt::mode(&meta.permissions()) & 0o077 != 0 {
                return Err("remote ticket must be readable only by its owner (chmod 600)".into());
            }
            let bytes: [u8; 48] = fs::read(&path)?
                .try_into()
                .map_err(|_| "incomplete remote ticket")?;
            let token = u128::from_le_bytes(bytes[32..].try_into()?);
            if bytes[..32] != key.as_bytes()[..] || token == 0 {
                return Err("invalid ticket for this remote room and profile".into());
            }
            if import.is_some_and(|other| other != token) {
                return Err("this device already has a different seat in this room".into());
            }
            let peer = join(token)?;
            if peer.token != token {
                return Err("room did not return the saved seat".into());
            }
            return Ok(peer);
        }
        Err(e) if e.kind() == ErrorKind::NotFound => {}
        Err(e) => return Err(e.into()),
    }

    // Reserve the first join before requesting a new seat. A second client
    // must never replace its sibling's return ticket.
    let pending = path.with_extension("pending");
    let mut options = OpenOptions::new();
    options.write(true).create_new(true);
    #[cfg(unix)]
    std::os::unix::fs::OpenOptionsExt::mode(&mut options, 0o600);
    let mut file = options.open(&pending).map_err(|e| match e.kind() {
        ErrorKind::AlreadyExists => {
            "remote join in progress or interrupted, inspect .local/remote before retrying".into()
        }
        _ => wire::Error::from(e),
    })?;
    let result = (|| {
        if path.try_exists()? {
            return Err("another client claimed this seat, retry after it leaves".into());
        }
        let peer = join(import.unwrap_or_default())?;
        if import.is_some_and(|token| token != peer.token) {
            return Err("room did not return the imported seat".into());
        }
        file.write_all(key.as_bytes())?;
        file.write_all(&peer.token.to_le_bytes())?;
        file.sync_all()?;
        drop(file);
        fs::rename(&pending, &path)?;
        Ok(peer)
    })();
    if result.is_err() {
        let _ = fs::remove_file(pending);
    }
    result
}
