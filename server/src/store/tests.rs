use super::*;
use std::{
    io::{BufRead, BufReader, Read},
    net::{TcpListener, TcpStream},
    thread,
};
use wire::{Hello, Reply, VERSION, harbor::Grip};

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
        survey: wire::worlds::signature(),
        token,
    }) {
        Reply::Welcome { slot, token, .. } => (slot as usize, token),
        Reply::Denied(_) | Reply::Chart { .. } => panic!("join failed"),
    }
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
    let (b, second) = join(&mut room, 0);
    let mut walk = scenario::Walk::route(&map, false);
    // Prime the actual trip without intermediate writes to the test
    // store. One absent sailor must receive the same durable reward.
    let mut detached = false;
    for _ in 0..scenario::VOYAGE_TICKS {
        let mut commands = [None; MAX];
        commands[a] = Some(walk.next(room.game.view(), a));
        if room.game.view().cargo.grip.held_by(a) && !detached {
            assert!(!room.game.view().won && room.claims.is_empty());
            room.leave(b);
            detached = true;
        }
        if matches!(room.game.view().cargo.grip, Grip::Stowing(_)) {
            room.advance(commands, false).unwrap();
            if room.game.view().won {
                break;
            }
        } else {
            room.game.step(commands);
        }
    }
    assert!(detached && room.game.view().won);
    assert!(room.game.view().players[b].trophy);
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

#[test]
fn a_delayed_ticket_is_not_silently_reassigned_during_a_voyage() {
    let mut room = Room::open(7, None).unwrap();
    let (a, ticket) = join(&mut room, 0);
    room.leave(a);
    room.accounts[a].left = 0;
    for i in 1..MAX {
        assert_eq!(join(&mut room, 0).0, i);
    }
    assert!(matches!(
        room.join(Hello {
            version: VERSION,
            token: 0,
            survey: wire::worlds::signature()
        }),
        Reply::Denied(_)
    ));
    assert_eq!(join(&mut room, ticket), (a, ticket));
}

#[test]
fn incompatible_island_data_cannot_allocate_a_seat() {
    let mut room = Room::open(wire::worlds::id(0), None).unwrap();
    let mut survey = wire::worlds::signature();
    survey[1] ^= 1;
    let before = room.game.hash();
    let reply = room.join(Hello {
        version: VERSION,
        token: 0,
        survey,
    });
    assert!(matches!(reply,Reply::Denied(ref reason) if reason.contains("update")));
    assert_eq!(room.game.hash(), before);
    assert_eq!(join(&mut room, 0).0, 0);
}
