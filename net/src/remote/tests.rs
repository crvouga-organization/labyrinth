use super::*;
use std::{env, path::PathBuf};

struct Temp(PathBuf);

impl Temp {
    fn new(name: &str) -> Self {
        let path = env::temp_dir().join(format!("lab-room-{name}-{}", std::process::id()));
        fs::create_dir(&path).unwrap();
        Self(path)
    }
}
impl Drop for Temp {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}

#[test]
fn only_the_worker_route_is_a_valid_remote_destination() {
    assert!(endpoint("wss://test.example:8443/rooms/blue_1-x/join").is_ok());
    for bad in [
        "ws://example.test/rooms/red/join",
        "https://example.test/rooms/red/join",
        "wss://example.test/room",
        "wss://example.test/rooms/red/join/",
        "wss://user:pass@example.test/rooms/red/join",
        "wss://example.test/rooms/red/join?ticket=1",
        "wss://example.test/rooms/red/join#fragment",
        "wss://example.test/rooms/../join",
        "wss://example.test/rooms/Red/join",
        "wss://example.test:0/rooms/red/join",
        "wss://example.test:65536/rooms/red/join",
        "wss://example.test/rooms/123456789012345678901234567890123/join",
    ] {
        assert!(endpoint(bad).is_err());
    }
    assert!(Client::join("192.0.2.1:80", 0).is_err());
    assert!(Client::join_saved("wss://example.test/rooms/red/join", Some("local")).is_err());
}

#[test]
fn a_failed_or_parallel_first_join_never_overwrites_a_seat() -> Result<()> {
    let root = Temp::new("parallel");
    let uri = endpoint("wss://example.test/rooms/red/join")?;
    let failed = saved(&root.0, &uri, "player", |token| {
        assert!(token == 0);
        assert!(saved(&root.0, &uri, "player", |_| panic!("double join")).is_err());
        Err("room is full".into())
    });
    assert!(failed.is_err());
    assert_eq!(root.0.join("remote").read_dir()?.count(), 0);
    Ok(())
}

#[cfg(unix)]
#[test]
fn rejects_symlinks_before_slot_allocation() -> Result<()> {
    let root = Temp::new("symlink");
    std::os::unix::fs::symlink(&root.0, root.0.join("remote"))?;
    let uri = endpoint("wss://example.test/rooms/red/join")?;
    assert!(saved(&root.0, &uri, "player", |_| panic!("unsafe directory")).is_err());
    Ok(())
}

// The fixture transports real binary frames between two independent network
// connections. Only the hosted edge is replaced by a loopback TLS endpoint.
#[test]
#[ignore = "requires openssl and a local server build, see net/README.md"]
fn secure_join_and_reconnect() -> Result<()> {
    use rustls::{
        ClientConfig, RootCertStore, ServerConfig, ServerConnection, StreamOwned,
        pki_types::{CertificateDer, PrivateKeyDer, pem::PemObject},
    };
    use std::{
        io::{BufRead, BufReader},
        net::{SocketAddr, TcpListener},
        process::{Child, Command, Stdio},
        thread,
    };

    struct Server(Child);
    impl Drop for Server {
        fn drop(&mut self) {
            let _ = self.0.kill();
            let _ = self.0.wait();
        }
    }
    let root = Temp::new("secure");
    let mut process = Server(
        Command::new(
            env::var_os("LABYRINTH_SERVER")
                .map(PathBuf::from)
                .unwrap_or_else(|| {
                    Path::new(env!("CARGO_MANIFEST_DIR")).join("../target/debug/server")
                }),
        )
        .env_remove("LABYRINTH_STORE")
        .args(["127.0.0.1:0", "7"])
        .stdout(Stdio::piped())
        .spawn()?,
    );
    let upstream: SocketAddr = BufReader::new(process.0.stdout.take().unwrap())
        .lines()
        .next()
        .ok_or("no local server address")??
        .parse()?;
    assert!(upstream.ip().is_loopback());
    let setup = Command::new("openssl")
        .current_dir(&root.0)
        .args([
            "req",
            "-x509",
            "-newkey",
            "ec",
            "-pkeyopt",
            "ec_paramgen_curve:prime256v1",
            "-nodes",
            "-days",
            "1",
            "-subj",
            "/CN=localhost",
            "-addext",
            "subjectAltName=DNS:localhost",
            "-addext",
            "basicConstraints=critical,CA:FALSE",
            "-keyout",
            "key.pem",
            "-out",
            "cert.pem",
        ])
        .output()?;
    assert!(setup.status.success());
    let cert = CertificateDer::from_pem_file(root.0.join("cert.pem"))?;
    let key = PrivateKeyDer::from_pem_file(root.0.join("key.pem"))?;
    let mut trust = RootCertStore::empty();
    trust.add(cert.clone())?;
    // Match the native client's ring provider for conventional TLS.
    #[allow(deprecated)]
    let provider = Arc::new(rustls::crypto::ring::default_provider());
    let roots = Arc::new(
        ClientConfig::builder_with_provider(provider.clone())
            .with_safe_default_protocol_versions()?
            .with_root_certificates(trust)
            .with_no_client_auth(),
    );
    let tls = Arc::new(
        ServerConfig::builder_with_provider(provider)
            .with_safe_default_protocol_versions()?
            .with_no_client_auth()
            .with_single_cert(vec![cert], key)?,
    );
    let listener = TcpListener::bind("127.0.0.1:0")?;
    let port = listener.local_addr()?.port();
    let relay = thread::spawn(move || -> Result<()> {
        for attempt in 0..4 {
            let socket = listener.accept()?.0;
            socket.set_read_timeout(Some(Duration::from_secs(5)))?;
            let mut encrypted = StreamOwned::new(ServerConnection::new(tls.clone())?, socket);
            if attempt < 2 {
                assert!(encrypted.conn.complete_io(&mut encrypted.sock).is_err());
                continue;
            }
            #[allow(clippy::result_large_err)]
            let check = |request: &tungstenite::handshake::server::Request, response| {
                assert_eq!(request.uri().path(), "/rooms/blue/join");
                Ok(response)
            };
            let mut edge = tungstenite::accept_hdr(encrypted, check)?;
            let (mut server, _) = tungstenite::client(
                format!("ws://{upstream}/room"),
                TcpStream::connect(upstream)?,
            )?;
            loop {
                let packet = edge.read()?;
                if packet.is_close() {
                    server.close(None)?;
                    let _ = server.read();
                    let _ = edge.flush();
                    break;
                }
                assert!(packet.is_binary() && packet.len() <= 256);
                server.send(packet)?;
                edge.send(server.read()?)?;
            }
        }
        Ok(())
    });
    let uri = endpoint(&format!("wss://localhost:{port}/rooms/blue/join"))?;
    let ip = endpoint(&format!("wss://127.0.0.1:{port}/rooms/blue/join"))?;
    assert!(dial(&uri, None).is_err(), "untrusted issuer");
    assert!(dial(&ip, Some(roots.clone())).is_err(), "wrong host");
    let mut seat = None;
    for i in 0..2 {
        let browser = if i == 1 {
            let path = root.0.join("remote").read_dir()?.next().unwrap()?.path();
            fs::remove_file(path)?;
            seat.map(|(_, token)| token)
        } else {
            None
        };
        let mut peer = resume(&root.0, &uri, "player", browser, |token| {
            Client::hello(dial(&uri, Some(roots.clone()))?, token)
        })?;
        assert!(seat.get_or_insert((peer.id, peer.token)) == &(peer.id, peer.token));
        let seq = peer.view.players[peer.id].ack + 1;
        peer.exchange(wire::Input {
            seq,
            ..Default::default()
        })?;
        assert_eq!(peer.view.players[peer.id].ack, seq);
        peer.close()?;
    }
    relay.join().unwrap()?;
    assert!(resume(&root.0, &uri, "player", Some(0), |_| panic!("empty ticket")).is_err());
    let other = seat.unwrap().1.wrapping_add(1);
    assert!(resume(&root.0, &uri, "player", Some(other), |_| panic!("different seat")).is_err());

    // Changing profiles, hosts, ports or room names must never send a saved
    // ticket. Reject a damaged ticket rather than creating another player.
    for (route, profile) in [
        (uri.clone(), "probe"),
        (ip, "player"),
        (endpoint("wss://localhost/rooms/blue/join")?, "player"),
        (
            endpoint(&format!("wss://localhost:{port}/rooms/red/join"))?,
            "player",
        ),
    ] {
        let _ = saved(&root.0, &route, profile, |token| {
            assert!(token == 0);
            Err("expected separate seat".into())
        });
    }
    let path = root.0.join("remote").read_dir()?.next().unwrap()?.path();
    #[cfg(unix)]
    assert_eq!(
        std::os::unix::fs::PermissionsExt::mode(&path.metadata()?.permissions()) & 0o777,
        0o600
    );
    fs::write(path, [0; 48])?;
    assert!(saved(&root.0, &uri, "player", |_| panic!("damaged ticket sent")).is_err());
    Ok(())
}
