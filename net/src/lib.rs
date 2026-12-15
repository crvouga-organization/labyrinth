//! Lockstep request/response transport. The server ticks independently of reads.
use bincode::Options;
use serde::{Serialize, de::DeserializeOwned};
use std::{
    fs,
    io::ErrorKind,
    net::{TcpStream, ToSocketAddrs},
    time::Duration,
};
use tungstenite::{Message, WebSocket, protocol::WebSocketConfig, stream::MaybeTlsStream};
use wire::*;
#[cfg(feature = "remote")]
pub mod remote;
mod survey;

pub struct Socket(WebSocket<MaybeTlsStream<TcpStream>>);
impl Socket {
    pub fn accept(s: TcpStream) -> Result<Self> {
        s.set_nodelay(true)?;
        s.set_read_timeout(Some(Duration::from_secs(12)))?;
        s.set_write_timeout(Some(Duration::from_secs(5)))?;
        let config = WebSocketConfig::default()
            .max_message_size(Some(256))
            .max_frame_size(Some(256));
        Ok(Self(
            tungstenite::accept_with_config(MaybeTlsStream::Plain(s), Some(config))
                .map_err(|e| e.to_string())?,
        ))
    }
    pub fn send(&mut self, value: &impl Serialize) -> Result<usize> {
        let data = bincode::serialize(value)?;
        let n = data.len();
        self.0.send(Message::Binary(data.into()))?;
        Ok(n)
    }
    pub fn recv<T: DeserializeOwned>(&mut self) -> Result<T> {
        self.recv_counted().map(|(value, _)| value)
    }
    // Count the frame we actually read, without serializing the world again
    // on every client tick just to measure its size.
    fn recv_counted<T: DeserializeOwned>(&mut self) -> Result<(T, usize)> {
        let bytes = loop {
            match self.0.read()? {
                Message::Binary(bytes) => break bytes,
                Message::Ping(_) => self.0.flush()?,
                Message::Pong(_) => continue,
                Message::Close(_) => {
                    let _ = self.0.flush();
                    return Err("connection closed".into());
                }
                _ => return Err("binary messages only".into()),
            }
        };
        let value = bincode::DefaultOptions::new()
            .with_fixint_encoding()
            .with_limit(65536)
            .reject_trailing_bytes()
            .deserialize(&bytes)?;
        Ok((value, bytes.len()))
    }
}
pub struct Client {
    pub sheep: stock::Flock,
    pub fodder_grams: u16,
    pub birds: [Bird; BIRDS],
    pub residents: [Resident; RESIDENTS],
    socket: Socket,
    pub id: usize,
    pub token: u128,
    pub map: Layout,
    pub view: View,
    pub bytes: usize,
}
impl Client {
    /// Local sessions retain the launcher's ticket-file convention. WSS
    /// credentials are always selected by origin and room, never by path.
    pub fn join_saved(addr: &str, local_ticket: Option<&str>) -> Result<Self> {
        if addr.starts_with("wss://") {
            if local_ticket.is_some() {
                return Err("omit the local ticket file when joining a remote room".into());
            }
            #[cfg(feature = "remote")]
            return remote::join_saved(addr, "player");
            #[cfg(not(feature = "remote"))]
            return Err("build the client with --features remote to use WSS".into());
        }
        let token = match local_ticket.map(fs::read_to_string).transpose() {
            Ok(Some(s)) => s.trim().parse().map_err(|_| "invalid local ticket")?,
            Ok(None) => 0,
            Err(e) if e.kind() == ErrorKind::NotFound => 0,
            Err(e) => return Err(e.into()),
        };
        let peer = Self::join(addr, token)?;
        if let Some(path) = local_ticket {
            fs::write(path, peer.token.to_string())?;
        }
        Ok(peer)
    }

    pub fn join(addr: &str, token: u128) -> Result<Self> {
        #[cfg(feature = "remote")]
        if addr.starts_with("wss://") {
            if token != 0 {
                return Err("use join_saved to reconnect to a remote room".into());
            }
            return remote::guest(addr);
        }
        if addr.contains("://") {
            return Err("use loopback HOST:PORT or build with --features remote and use wss://HOST/rooms/ROOM/join".into());
        }
        let local: Vec<_> = addr
            .to_socket_addrs()?
            .filter(|a| a.ip().is_loopback())
            .collect();
        if local.is_empty() {
            return Err("remote rooms require wss://HOST/rooms/ROOM/join".into());
        }
        let stream = TcpStream::connect(&local[..])?;
        stream.set_nodelay(true)?;
        stream.set_read_timeout(Some(Duration::from_secs(10)))?;
        let socket = Socket(
            tungstenite::client(format!("ws://{addr}/room"), MaybeTlsStream::Plain(stream))
                .map_err(|e| e.to_string())?
                .0,
        );
        Self::hello(socket, token)
    }

    fn hello(mut socket: Socket, token: u128) -> Result<Self> {
        socket
            .send(&Hello {
                version: VERSION,
                survey: worlds::signature(),
                token,
            })
            .map_err(|_| "could not send room greeting")?;
        let reply = match socket.recv::<Reply>()? {
            Reply::Chart {
                seed,
                digest,
                generation,
            } => {
                survey::receive(&mut socket, seed, digest, generation)?;
                socket.recv::<Reply>()?
            }
            reply => reply,
        };
        match reply {
            Reply::Chart { .. } => Err("unexpected second island offer".into()),
            Reply::Welcome {
                slot,
                token,
                map,
                mut view,
                hold,
            } if (slot as usize) < MAX && token != 0 => {
                worlds::try_slot(map.seed)?;
                view.hold = hold;
                Ok(Self {
                    sheep: Default::default(),
                    fodder_grams: 0,
                    birds: Default::default(),
                    residents: Default::default(),
                    socket,
                    id: slot as usize,
                    token,
                    map,
                    view,
                    bytes: 0,
                })
            }
            Reply::Welcome { .. } => Err("server sent an invalid seat or ticket".into()),
            Reply::Denied(e) => Err(match e.as_str() {
                "incompatible protocol"
                | "world content differs, update Labyrinth before joining"
                | "room full or unknown return ticket"
                | "already connected" => e.into(),
                _ => "room denied the connection".into(),
            }),
        }
    }

    pub fn close(mut self) -> Result<()> {
        self.socket.0.close(None)?;
        match self.socket.0.read() {
            Ok(Message::Close(_)) | Err(tungstenite::Error::ConnectionClosed) => Ok(()),
            _ => Err("connection closed without acknowledgement".into()),
        }
    }
    pub fn exchange(&mut self, input: Input) -> Result<()> {
        self.bytes += self.socket.send(&input)?;
        let (u, len): (Update, usize) = self.socket.recv_counted()?;
        self.bytes += len;
        if let Some(m) = u.map {
            worlds::try_slot(m.seed)?;
            self.map = m
        }
        self.sheep = u.sheep;
        self.fodder_grams = u.fodder_grams;
        self.birds = u.birds;
        self.residents = u.residents;
        let hold = u.banked.unwrap_or(self.view.hold);
        self.view = u.view;
        self.view.hold = hold;
        Ok(())
    }
}

#[test]
fn voyage_snapshots_preserve_state_and_fit_the_live_payload() {
    let mut view = View {
        tick: 0xAB_CDE1,
        apple: Some(p(11., 2.)),
        holder: Some(2),
        ..View::default()
    };
    view.lock.caught = true;
    view.lock.shortcut_lift = 1.019;
    view.cargo.grip = harbor::Grip::Stowing(3);
    for (i, player) in view.players.iter_mut().enumerate() {
        player.body = Actor {
            pos: p(89.6789, -488.012),
            y: 2.7,
            yaw: 2.96,
            alive: true,
            moving: i % 2 == 0,
        };
        player.ack = u64::from(u32::MAX) - i as u64;
        player.life = [Life::Down, Life::Asleep, Life::Awake, Life::Dead][i];
        player.voice = u8::MAX;
        player.pitch = -0.356;
        player.selected = i as u8;
        player.slots[i] = true;
        player.online = i != 3;
        player.trophy = i < 2;
    }
    let mut u = Update {
        sheep: Default::default(),
        fodder_grams: 0,
        banked: None,
        birds: [Bird::default(); BIRDS],
        residents: [Resident::default(); RESIDENTS],
        view,
        map: None,
    };
    for long in [false, true] {
        if long {
            u.view.players[0].ack = u64::MAX;
        }
        let buf = bincode::serialize(&u).unwrap();
        // The Cloudflare health probe also reads this tick by byte offset.
        let index = BIRDS * 12 + RESIDENTS * 10;
        assert_eq!(
            u64::from_le_bytes(buf[index..index + 8].try_into().unwrap()),
            u.view.tick
        );
        let copy: Update = bincode::deserialize(&buf).unwrap();
        assert_eq!(
            bincode::serialize(&copy.view).unwrap(),
            bincode::serialize(&u.view).unwrap()
        );
        assert!(copy.view.lock.caught);
        assert_eq!(copy.view.lock.shortcut_lift, 1.019);
        assert!(matches!(copy.view.cargo.grip, harbor::Grip::Stowing(3)));
        let payload = buf.len() + bincode::serialized_size(&Input::default()).unwrap() as usize;
        if !long {
            assert!(
                payload * HZ as usize <= 16 * 1024,
                "payload {payload} B/tick"
            );
        }
    }
}
