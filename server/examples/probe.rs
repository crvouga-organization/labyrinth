//! cargo build --locked -p server
//! cargo run --locked -p server --example probe
//! Seed 7, real server process and one thread per loopback client. No media.
//! Cold start ends at the published address. Peak RSS is null without Linux procfs.
//! Tick percentiles use nearest ranks from the first server's completed batches.
use net::Client;
use std::{
    env, fs,
    io::{BufRead, BufReader},
    net::SocketAddr,
    path::{Path, PathBuf},
    process::{Child, Command, Stdio},
    sync::mpsc,
    thread,
    time::{Duration, Instant},
};
use wire::{Action, HZ, Input, P, Player, Result, p};

const BOTS: usize = 4;

struct Scratch(PathBuf);
impl Drop for Scratch {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}

struct Server(Child);
impl Drop for Server {
    fn drop(&mut self) {
        let _ = self.0.kill();
        let _ = self.0.wait();
    }
}

fn launch(dir: &Path) -> Result<(Server, String)> {
    // Resolve the sibling binary from the example's Cargo profile directory.
    let exe = env::current_exe()?;
    let binary = exe
        .ancestors()
        .nth(2)
        .unwrap()
        .join(format!("server{}", env::consts::EXE_SUFFIX));
    let mut server = Server(
        Command::new(&binary)
            .args(["127.0.0.1:0", "7"])
            .arg(dir.join("room.save"))
            .arg(dir.join("ticks"))
            .stdout(Stdio::piped())
            .spawn()
            .map_err(|e| {
                format!(
                    "{}: {e}. Run cargo build --locked -p server first",
                    binary.display()
                )
            })?,
    );
    let stdout = server.0.stdout.take().unwrap();
    let (send, recv) = mpsc::channel();
    thread::spawn(move || {
        let _ = send.send(BufReader::new(stdout).lines().next());
    });
    let addr: SocketAddr = recv
        .recv_timeout(Duration::from_secs(5))?
        .ok_or("server exited before publishing its address")??
        .parse()?;
    assert!(addr.ip().is_loopback() && addr.port() != 0);
    Ok((server, addr.to_string()))
}

fn exchange(bot: &mut Client, input: Input) -> Result<()> {
    assert!(input.valid());
    let tick = bot.view.tick;
    let ack = bot.view.players[bot.id].ack.max(input.seq);
    bot.exchange(input)?;
    assert!(bot.view.tick > tick);
    assert_eq!(bot.view.players[bot.id].ack, ack);
    Ok(())
}

fn advance(bot: &mut Client, walk: P) -> Result<()> {
    let seq = bot.view.players[bot.id].ack + 1;
    exchange(
        bot,
        Input {
            seq,
            walk,
            ..Input::default()
        },
    )
}

fn pickup(seq: u64) -> Input {
    Input {
        seq,
        walk: p(0., 1.),
        action: Action::Use,
        loud: 17,
        ..Input::default()
    }
}

fn play(bot: &mut Client) -> Result<()> {
    let start = bot.view.players[bot.id].body.pos;
    let mut waypoints = [wire::harbor::PIER.center,wire::START].into_iter().chain(bot.map.route())
        .chain([bot.map.barrel - p(0., 1.25)])
        .peekable();
    for step in 0..HZ * 155 {
        let me = bot.view.players[bot.id];
        let seq = me.ack + 1;
        let mut input = Input {
            seq,
            ..Input::default()
        };
        if bot.id == 0 && bot.view.tick >= wire::harbor::ARRIVAL {
            while waypoints.next_if(|q| me.body.pos.dist(*q) < 0.15).is_some() {}
            if let Some(q) = waypoints.peek() {
                input.walk = (*q - me.body.pos).unit();
                input.yaw = input.walk.yaw();
            } else {
                input = pickup(seq);
            }
        } else if step < 4 {
            input.walk = p(0., 1.);
        }
        exchange(bot, input)?;
        if bot.view.holder == Some(0) {
            assert!(bot.view.players.iter().all(|p| p.online));
            assert!(bot.view.players[bot.id].body.pos.dist(start) > 0.4);
            assert_eq!(bot.view.players[0].voice, 17);
            assert!(bot.view.players[0].body.pos.dist(bot.view.barrel.pos) < 2.05);
            return Ok(());
        }
    }
    Err(format!(
        "bot {} timed out waiting for pickup: {:?}",
        bot.id, bot.view
    )
    .into())
}

fn check_owner(bot: &Client, expected: Player) {
    let owner = bot.view.players[0];
    assert_eq!(owner.ack, expected.ack);
    assert!(owner.body.pos.dist(expected.body.pos) < 0.01);
}

fn assert_moved(bot: &Client) {
    assert!(bot.view.barrel.pos.z > bot.map.barrel.z + 1.0);
}

fn wait_offline(peer: &mut Client, expected: Player) -> Result<()> {
    for _ in 0..2 * HZ {
        advance(peer, P::default())?;
        if !peer.view.players[0].online {
            check_owner(peer, expected);
            assert_eq!(peer.view.holder, None);
            assert_moved(peer);
            assert_eq!(peer.view.players[0].voice, 0);
            return Ok(());
        }
    }
    Err("peer did not observe disconnect".into())
}

fn rejoin(addr: &str, token: u128, expected: Player) -> Result<Client> {
    let bot = Client::join(addr, token)?;
    assert!(bot.id == 0 && bot.token == token && bot.view.players[0].online);
    assert_eq!(bot.view.holder, None);
    check_owner(&bot, expected);
    assert_moved(&bot);
    Ok(bot)
}

fn peak_rss_kib(server: &Server) -> Option<u64> {
    let status = fs::read_to_string(format!("/proc/{}/status", server.0.id())).ok()?;
    status
        .lines()
        .find_map(|l| l.strip_prefix("VmHWM:"))?
        .split_whitespace()
        .next()?
        .parse()
        .ok()
}

fn tick_samples(dir: &Path) -> Result<Vec<u64>> {
    // The server truncates and rewrites this file every 30 active ticks.
    for _ in 0..3 {
        if let Ok(samples) = bincode::deserialize(&fs::read(dir.join("ticks"))?) {
            return Ok(samples);
        }
        thread::sleep(Duration::from_millis(10));
    }
    Err("could not read a complete batch of tick samples".into())
}

fn probe(dir: &Path) -> Result<()> {
    let start = Instant::now();
    let (server, addr) = launch(dir)?;
    let cold_start_us = start.elapsed().as_micros();
    let mut bots = Vec::new();
    for id in 0..BOTS {
        let bot = Client::join(&addr, 0)?;
        assert_eq!(bot.id, id);
        assert_ne!(bot.token, 0);
        assert_eq!(bot.view.holder, None);
        bots.push(bot);
    }
    match Client::join(&addr, 0) {
        Err(e) if e.to_string() == "room full or unknown return ticket" => {}
        Err(e) => return Err(e),
        Ok(_) => return Err("fifth bot was admitted".into()),
    }

    // Client::bytes counts the two bincode payloads per exchange, excluding framing and join.
    let start = Instant::now();
    thread::scope(|scope| {
        let workers: Vec<_> = bots.iter_mut().map(|b| scope.spawn(|| play(b))).collect();
        workers.into_iter().try_for_each(|w| w.join().unwrap())
    })?;
    let seconds = start.elapsed().as_secs_f64();
    let rates: Vec<_> = bots
        .iter()
        .map(|b| (b.bytes as f64 / seconds).round() as u64)
        .collect();

    let mut leader = bots.remove(0);
    let token = leader.token;
    let picked = leader.view.players[0];
    for peer in &bots {
        check_owner(peer, picked);
    }
    // Either repeating Use or accepting a late Drop would release the barrel.
    for input in [
        pickup(picked.ack),
        Input {
            seq: picked.ack - 1,
            action: Action::Drop,
            ..Input::default()
        },
    ] {
        exchange(&mut leader, input)?;
        check_owner(&leader, picked);
        assert_eq!(leader.view.players[0].voice, 17);
        assert_eq!(leader.view.holder, Some(0));
    }
    // Move the barrel far enough that a fresh world cannot pass the save check.
    for seq in picked.ack + 1..=picked.ack + 24 {
        exchange(
            &mut leader,
            Input {
                seq,
                walk: p(0., 1.),
                loud: 17,
                ..Input::default()
            },
        )?;
        assert_eq!(leader.view.holder, Some(0));
    }
    let carried = leader.view.players[0];
    assert_moved(&leader);
    drop(leader);
    for peer in &mut bots {
        wait_offline(peer, carried)?;
    }
    let mut back = rejoin(&addr, token, carried)?;
    advance(&mut back, p(1., 0.))?;
    let saved = back.view.players[0];
    assert!(saved.body.pos.dist(carried.body.pos) > 0.1);
    let tick = back.view.tick;
    drop(back);
    // The server saves membership changes before replying to this observer.
    wait_offline(&mut bots[0], saved)?;
    let peak_kib = peak_rss_kib(&server).map_or_else(|| "null".to_string(), |k| k.to_string());
    let mut samples = tick_samples(dir)?;
    drop(server);

    assert!(samples.len() >= 100);
    samples.sort_unstable();
    let percentile = |p: usize| samples[(samples.len() * p).div_ceil(100) - 1];
    let (_restarted, addr) = launch(dir)?;
    let mut restored = rejoin(&addr, token, saved)?;
    assert!(restored.view.tick >= tick);
    assert!(restored.view.players[1..].iter().all(|pl| !pl.online));
    for peer in &mut bots {
        let back = Client::join(&addr, peer.token)?;
        assert!(back.id == peer.id && back.token == peer.token);
        check_owner(&back, saved);
        *peer = back;
    }
    advance(&mut restored, P::default())?;
    assert!(restored.view.players.iter().all(|pl| pl.online));
    assert_moved(&restored);

    println!(
        "{{\"seed\":7,\"bots\":{BOTS},\"fifth_denied\":true,\"moved\":true,\"barrel_pickup_replicated\":true,\
         \"duplicate_ignored\":true,\"late_ignored\":true,\"reconnected\":true,\"save_restored\":true,\
         \"voice\":\"level_only_no_media\",\"cold_start_us\":{cold_start_us},\"server_peak_rss_kib\":{peak_kib},\
         \"player_payload_Bps\":{rates:?},\"tick_us\":{{\"samples\":{},\"p50\":{},\"p95\":{},\"p99\":{}}}}}",
        samples.len(),
        percentile(50),
        percentile(95),
        percentile(99)
    );
    let deadline_us = 1_000_000 / u64::from(HZ);
    if percentile(99) >= deadline_us {
        return Err(format!("p99 exceeded the {deadline_us} µs tick budget. Repeat cargo run --locked -p server --example probe on an idle host").into());
    }
    if rates.iter().any(|&bytes| bytes > 16 * 1024) {
        return Err(
            "Player payload exceeds 16 KiB/s. Inspect wire::Update and rerun the four-client probe"
                .into(),
        );
    }
    Ok(())
}

fn main() -> Result<()> {
    let root = Path::new(env!("CARGO_MANIFEST_DIR")).join("../.local");
    fs::create_dir_all(&root)?;
    let mut nonce = [0; 8];
    getrandom::fill(&mut nonce).expect("OS entropy");
    let dir = root.join(format!("probe-{:016x}", u64::from_ne_bytes(nonce)));
    fs::create_dir(&dir)?;
    probe(&Scratch(dir).0)
}
