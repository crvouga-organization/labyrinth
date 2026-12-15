//! One expedition, one clock. Socket readers may submit at most one pending command.
mod store;
use net::Socket;
use serde::{Deserialize, Serialize};
use sim::Expedition;
use std::{
    fs,
    net::{TcpListener, TcpStream},
    path::Path,
    sync::mpsc::{self, SyncSender},
    thread,
    time::{Duration, Instant, SystemTime, UNIX_EPOCH},
};
use store::Storage;
use wire::*;
#[derive(Serialize, Deserialize, Default, Clone, Copy)]
struct Account {
    token: u128,
    left: u64,
}
pub struct Room {
    game: Expedition,
    accounts: [Account; MAX],
    storage: Storage,
    claims: Vec<store::Claim>,
    generation: u64,
    tuning: Option<mpsc::Receiver<sim::Rules>>,
}
fn now() -> u64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_secs()
}
impl Room {
    /// Local verification only. Never changes a persisted clock.
    pub fn capture(seed: u64, clock: u32) -> Self {
        Self::fixture(Expedition::fixture_at_clock(seed, clock))
    }
    pub fn preview(seed: u64, rules: sim::Rules) -> Self {
        Self::fixture(Expedition::configured(seed, rules))
    }
    pub fn fixture(game: Expedition) -> Self {
        Self {
            game,
            accounts: Default::default(),
            storage: Storage::Memory,
            claims: vec![],
            generation: 0,
            tuning: None,
        }
    }
    pub fn development(&mut self, updates: mpsc::Receiver<sim::Rules>) {
        self.tuning = Some(updates);
    }
    fn join(&mut self, h: Hello) -> Reply {
        if h.version != VERSION {
            return Reply::Denied("incompatible protocol".into());
        }
        if h.survey != wire::worlds::signature() {
            return Reply::Denied("world content differs, update Labyrinth before joining".into());
        }
        let found = if h.token != 0 {
            self.accounts.iter().position(|a| a.token == h.token)
        } else {
            // An empty berth always wins. A long voyage can outlast a
            // teammate's reconnection window, including after they die.
            // Keep their identity through delivery or party loss.
            let v = self.game.view();
            self.accounts.iter().position(|a| a.token == 0).or_else(|| {
                self.accounts.iter().enumerate().position(|(i, a)| {
                    (v.won || v.wipe || !self.game.participated(i))
                        && !v.players[i].online
                        && now().saturating_sub(a.left) > 300
                })
            })
        };
        let Some(i) = found else {
            return Reply::Denied("room full or unknown return ticket".into());
        };
        if self.game.view().players[i].online {
            return Reply::Denied("already connected".into());
        }
        if h.token == 0 {
            let mut token = [0; 16];
            getrandom::fill(&mut token).expect("OS entropy");
            if self.accounts[i].token != 0 {
                self.game.forget(i)
            }
            self.accounts[i].token = u128::from_le_bytes(token);
        }
        self.game.join(i);
        Reply::Welcome {
            slot: i as u8,
            token: self.accounts[i].token,
            map: self.game.map().clone(),
            view: self.game.view().clone(),
            hold: self.game.view().hold,
        }
    }
    fn leave(&mut self, i: usize) {
        self.game.leave(i);
        self.accounts[i].left = now();
    }
}
enum Event {
    Join(Hello, SyncSender<Reply>),
    Step(usize, Input, SyncSender<Update>),
    Leave(usize),
    Shutdown,
}
fn session(s: TcpStream, tx: SyncSender<Event>) -> Result<()> {
    let mut socket = Socket::accept(s)?;
    let (send, recv) = mpsc::sync_channel(1);
    let hello = socket.room_greeting()?;
    tx.send(Event::Join(hello, send))?;
    let reply = recv.recv()?;
    let Reply::Welcome { slot, .. } = reply else {
        socket.send(&reply)?;
        return Ok(());
    };
    let id = slot as usize;
    let result = (|| -> Result<()> {
        socket.send(&reply)?;
        loop {
            let c: Input = socket.recv()?;
            let (send, recv) = mpsc::sync_channel(1);
            tx.send(Event::Step(id, c, send))?;
            socket.send(&recv.recv()?)?;
        }
    })();
    let _ = tx.send(Event::Leave(id));
    result
}
pub fn serve(listener: TcpListener, mut room: Room, metrics: Option<&Path>) -> Result<()> {
    let (tx, rx) = mpsc::sync_channel(32);
    // The installed game owns a private loopback room. EOF also fires if
    // the launcher crashes. Hosted rooms have a different lifecycle.
    if matches!(room.storage, Storage::Local { .. })
        && std::env::var_os("LAB_DESKTOP_PIPE").is_some()
    {
        let owner = tx.clone();
        thread::spawn(move || {
            let _ = std::io::copy(&mut std::io::stdin().lock(), &mut std::io::sink());
            let _ = owner.send(Event::Shutdown);
        });
    }
    thread::spawn(move || {
        for s in listener.incoming().flatten() {
            let t = tx.clone();
            thread::spawn(move || {
                let _ = session(s, t);
            });
        }
    });
    let mut next = Instant::now();
    let mut delivered_run = [None; MAX];
    let mut delivered_hold = [None; MAX];
    let mut samples = Vec::new();
    let interval = Duration::from_secs_f64(1. / HZ as f64);
    loop {
        next += interval;
        let mut inputs = [None; MAX];
        let mut replies = vec![];
        let mut dirty = false;
        while let Ok(e) = rx.recv_timeout(next.saturating_duration_since(Instant::now())) {
            match e {
                Event::Shutdown => {
                    for i in 0..MAX {
                        if room.game.view().players[i].online {
                            room.leave(i);
                        }
                    }
                    return room.save();
                }
                Event::Join(h, out) => {
                    let reply = room.join(h);
                    if let Reply::Welcome { slot, ref view, .. } = reply {
                        delivered_run[slot as usize] = Some(view.run);
                        delivered_hold[slot as usize] = Some(view.hold);
                        // A hosted ticket must be recoverable before it is issued.
                        if matches!(room.storage, Storage::Private(_)) {
                            room.save()?;
                        } else {
                            dirty = true;
                        }
                    }
                    if let Err(mpsc::SendError(Reply::Welcome { slot, .. })) = out.send(reply) {
                        room.leave(slot as usize);
                        dirty = true;
                    }
                }
                Event::Leave(i) => {
                    room.leave(i);
                    dirty = true
                }
                Event::Step(i, c, out) => {
                    inputs[i] = Some(c);
                    replies.push((i, out))
                }
            }
            if Instant::now() >= next {
                break;
            }
        }
        let start = Instant::now();
        if let Some(channel) = &room.tuning
            && let Ok(rules) = channel.try_recv()
        {
            if room.game.tune(rules) {
                eprintln!(
                    "Applied compatible pack changes at tick {}",
                    room.game.view().tick
                );
                dirty = true;
            } else {
                eprintln!(
                    "Collision or layout changed. This save retains its original packs. Choose a fresh seed to use the new scene."
                );
            }
        }
        let active = room.game.view().players.iter().any(|pl| pl.online);
        room.advance(inputs, dirty)?;
        for (i, out) in replies {
            let run = room.game.view().run;
            let _ = out.send(Update {
                birds: room.game.birds(),
                sheep: room.game.sheep(),
                fodder_grams: room.game.fodder_grams(),
                banked: (delivered_hold[i] != Some(room.game.view().hold))
                    .then_some(room.game.view().hold),
                residents: room.game.residents(),
                view: room.game.view().clone(),
                map: (delivered_run[i] != Some(run)).then(|| room.game.map().clone()),
            });
            delivered_run[i] = Some(run);
            delivered_hold[i] = Some(room.game.view().hold);
        }
        if let Some(path) = metrics
            && active
        {
            samples.push(start.elapsed().as_micros() as u64);
            if samples.len().is_multiple_of(30) {
                fs::write(path, bincode::serialize(&samples)?)?
            }
            if samples.len() > 18000 {
                samples.clear()
            }
        }
        if start > next + interval {
            next = start
        }
    }
}
