//! Lockstep request/response transport. The server ticks independently of reads.
use bincode::Options;
use serde::{Serialize, de::DeserializeOwned};
use std::{net::TcpStream, time::Duration};
use tungstenite::{Message, WebSocket, protocol::WebSocketConfig};
use wire::*;
pub struct Socket(WebSocket<TcpStream>);
impl Socket {
    pub fn accept(s: TcpStream) -> Result<Self> {
        s.set_nodelay(true)?;
        s.set_read_timeout(Some(Duration::from_secs(12)))?;
        s.set_write_timeout(Some(Duration::from_secs(5)))?;
        let config = WebSocketConfig::default()
            .max_message_size(Some(256))
            .max_frame_size(Some(256));
        Ok(Self(
            tungstenite::accept_with_config(s, Some(config)).map_err(|e| e.to_string())?,
        ))
    }
    pub fn send(&mut self, value: &impl Serialize) -> Result<usize> {
        let data = bincode::serialize(value)?;
        let n = data.len();
        self.0.send(Message::Binary(data.into()))?;
        Ok(n)
    }
    pub fn recv<T: DeserializeOwned>(&mut self) -> Result<T> {
        let Message::Binary(bytes) = self.0.read()? else {
            return Err("binary messages only".into());
        };
        Ok(bincode::DefaultOptions::new()
            .with_fixint_encoding()
            .with_limit(65536)
            .reject_trailing_bytes()
            .deserialize(&bytes)?)
    }
}
pub struct Client {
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
    pub fn join(addr: &str, token: u128) -> Result<Self> {
        let stream = TcpStream::connect(addr)?;
        stream.set_nodelay(true)?;
        stream.set_read_timeout(Some(Duration::from_secs(10)))?;
        let mut socket = Socket(
            tungstenite::client(format!("ws://{addr}/room"), stream)
                .map_err(|e| e.to_string())?
                .0,
        );
        socket.send(&Hello {
            version: VERSION,
            token,
        })?;
        match socket.recv::<Reply>()? {
            Reply::Welcome {
                slot,
                token,
                map,
                view,
            } => Ok(Self {
                birds: Default::default(),
                residents: Default::default(),
                socket,
                id: slot as usize,
                token,
                map,
                view,
                bytes: 0,
            }),
            Reply::Denied(e) => Err(e.into()),
        }
    }
    pub fn exchange(&mut self, input: Input) -> Result<()> {
        self.bytes += self.socket.send(&input)?;
        let u: Update = self.socket.recv()?;
        self.bytes += bincode::serialized_size(&u)? as usize;
        if let Some(m) = u.map {
            self.map = m
        }
        self.birds = u.birds;
        self.residents = u.residents;
        self.view = u.view;
        Ok(())
    }
}
