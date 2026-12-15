use super::*;
use std::{
    io::{BufRead, BufReader, Read},
    net::{TcpListener, TcpStream},
    thread,
};
use wire::{Action, Hello, Input, P, Reply, VERSION, p};

struct Exchange {
    stream: TcpStream,
    body: Vec<u8>,
}

impl Exchange {
    fn receive(listener: &TcpListener, expected: &str) -> Self {
        let (mut stream, _) = listener.accept().unwrap();
        let mut r = BufReader::new(&mut stream);
        let mut line = String::new();
        r.read_line(&mut line).unwrap();
        assert_eq!(line, format!("{expected} HTTP/1.1\r\n"));
        let mut size = None;
        loop {
            line.clear();
            assert!(r.read_line(&mut line).unwrap() > 0);
            if line == "\r\n" {
                break;
            }
            if let Some(value) = line.strip_prefix("Content-Length: ") {
                size = Some(value.trim().parse::<usize>().unwrap());
            }
        }
        assert_eq!(size.is_none(), expected.starts_with("GET "));
        let mut body = vec![0; size.unwrap_or_default()];
        r.read_exact(&mut body).unwrap();
        Self { stream, body }
    }
    fn respond(mut self, status: u16, body: &[u8]) {
        write!(
            self.stream,
            "HTTP/1.1 {status} Test\r\nContent-Length: {}\r\n\r\n",
            body.len()
        )
        .unwrap();
        self.stream.write_all(body).unwrap();
    }
}

fn join(room: &mut Room, token: u128) -> (usize, u128) {
    match room.join(Hello {
        version: VERSION,
        token,
    }) {
        Reply::Welcome { slot, token, .. } => (slot as usize, token),
        Reply::Denied(_) => panic!("join failed"),
    }
}

fn walk(room: &mut Room, i: usize, q: P) {
    for _ in 0..400 {
        let player = room.game.view().players[i];
        let d = q - player.body.pos;
        if d.len() < 0.14 {
            return;
        }
        let mut inputs = [None; MAX];
        inputs[i] = Some(Input {
            seq: player.ack + 1,
            walk: d.unit(),
            yaw: d.yaw(),
            ..Default::default()
        });
        room.game.step(inputs);
    }
    panic!("blocked on the way to {q:?}");
}

#[test]
fn a_saved_win_survives_lost_replies_restart_and_duplicate_delivery() {
    let listener = TcpListener::bind("127.0.0.1:0").unwrap();
    let url = format!("http://{}", listener.local_addr().unwrap());
    let store = thread::spawn(move || {
        let recv = |request| Exchange::receive(&listener, request);
        recv("GET /checkpoint").respond(204, &[]);
        // Commit the winning checkpoint but lose the reply.
        let saved = recv("PUT /checkpoint").body;
        let retry = recv("PUT /checkpoint");
        assert!(retry.body == saved);
        retry.respond(204, &[]);
        let snapshot = Room::decode(&saved).unwrap();
        assert!(snapshot.game.view().won);
        assert_eq!((snapshot.generation, snapshot.claims.len()), (1, 2));
        // D1 is down while the first authority exits. The replacement
        // must deliver both original winners before accepting anyone.
        for _ in 0..3 {
            recv("POST /claim/0").respond(503, &[]);
        }
        recv("GET /checkpoint").respond(200, &saved);
        let lost = recv("POST /claim/0").body;
        let mut tickets = vec![];
        for _ in 0..2 {
            let request = recv("POST /claim/0");
            let ticket = u128::from_le_bytes(request.body.as_slice().try_into().unwrap());
            tickets.push(ticket);
            request.respond(204, &[]);
        }
        assert!(lost == tickets[0].to_le_bytes());
        let next = recv("PUT /checkpoint");
        let clean = Room::decode(&next.body).unwrap();
        assert!(clean.claims.is_empty());
        assert_eq!(clean.generation, 2);
        // An empty outbox preserves the exact three-field legacy save.
        let _: (u64, [Account; MAX], Vec<u8>) = bincode::options()
            .with_fixint_encoding()
            .reject_trailing_bytes()
            .deserialize(&next.body)
            .unwrap();
        next.respond(204, &[]);
        recv("PUT /checkpoint").respond(409, &[]);
        tickets
    });

    let mut room = Room::hosted(7, &url).unwrap();
    let (a, first) = join(&mut room, 0);
    let map = room.game.map().clone();
    for q in map.route() {
        walk(&mut room, a, q);
    }
    walk(&mut room, a, p(0., map.plate.z));
    walk(&mut room, a, map.plate);
    let (b, second) = join(&mut room, 0);
    for q in map.route() {
        walk(&mut room, b, q);
    }
    walk(&mut room, b, map.prize);
    let mut commands = [None; MAX];
    commands[b] = Some(Input {
        seq: room.game.view().players[b].ack + 1,
        action: Action::Use,
        ..Default::default()
    });
    room.advance(commands, false).unwrap();
    assert_eq!(room.claims.len(), 2);
    drop(room);

    let mut room = Room::hosted(42, &url).unwrap();
    assert_eq!(room.game.map().seed, map.seed);
    assert!(room.game.view().won && room.claims.is_empty());
    assert!(join(&mut room, first) == (a, first));
    room.save().unwrap();
    assert!(room.save().unwrap_err().to_string().contains("409"));
    assert_eq!(room.generation, 2);
    let mut tickets = store.join().unwrap();
    tickets.sort_unstable();
    assert!(tickets == [first.min(second), first.max(second)]);
}

#[test]
fn never_create_a_new_room_over_a_broken_or_fenced_checkpoint() {
    for status in [200, 409, 503] {
        let listener = TcpListener::bind("127.0.0.1:0").unwrap();
        let url = format!("http://{}", listener.local_addr().unwrap());
        let store = thread::spawn(move || {
            Exchange::receive(&listener, "GET /checkpoint").respond(status, b"broken");
        });
        assert!(Room::hosted(7, &url).is_err());
        store.join().unwrap();
    }
    for url in [
        "https://store.internal",
        "http://store.internal/room",
        "http://127.0.0.1:0",
        "http://example.com",
    ] {
        assert!(Http::new(url).is_err());
    }
}
