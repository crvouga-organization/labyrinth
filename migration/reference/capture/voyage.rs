//! Witness the merged game's route with public inputs and real checkpoint round trips.
use super::*;
use scenario::Walk;
use std::{
    collections::BTreeMap,
    fs::File,
    io::{BufRead, BufReader, BufWriter, Write},
};
use wire::{DAY, View, flagship, harbor, valley};

struct Log<'a> {
    root: &'a Path,
    commands: BufWriter<File>,
    moments: BTreeMap<String, Value>,
}

fn state(game: &Expedition) -> Value {
    let view = game.view();
    let mut data = frame(game);
    data["seed"] = json!(game.map().seed.to_string());
    data["crossing"] = json!(view.crossing);
    data["cargo"] = json!(view.cargo);
    data["lock"] = json!(view.lock);
    data["found"] = json!(view.found);
    data["trophy"] = json!(view.players[0].trophy);
    data["display"] = json!(
        view.hold
            .recent()
            .map(|i| i.to_string())
            .collect::<Vec<_>>()
    );
    data["blake3"] = json!(game.hash());
    data
}

impl Log<'_> {
    fn command(&mut self, op: &impl serde::Serialize) {
        serde_json::to_writer(&mut self.commands, op).unwrap();
        self.commands.write_all(b"\n").unwrap();
    }

    fn step(&mut self, game: &mut Expedition, input: Input) {
        assert!(input.valid());
        self.command(&input);
        game.step([Some(input), None, None, None]);
    }

    fn reload(&mut self, game: &mut Expedition, label: &str) {
        let id = format!("{}-{label}", game.view().run);
        if self.moments.contains_key(&id) {
            return;
        }
        let bytes = game.checkpoint();
        let before = state(game);
        *game = Expedition::restore(&bytes).unwrap();
        assert_eq!(game.checkpoint(), bytes);
        assert_eq!(state(game), before);
        fs::write(self.root.join(format!("{id}.bin")), bytes).unwrap();
        self.command(&json!({"reload":id}));
        self.moments.insert(id, before);
    }
}

fn press(view: &View, action: Action) -> Input {
    let me = view.players[0];
    Input {
        seq: me.ack + 1,
        action,
        yaw: me.body.yaw,
        ..Default::default()
    }
}

// Require the segment to cross the clear opening, including the Tideglass itself.
fn crossed(door: valley::Portal, from: wire::P, to: wire::P) -> bool {
    let a = door.offset(from).0;
    let b = door.offset(to).0;
    a >= 0. && b < 0. && door.offset(from + (to - from) * (a / (a - b))).1 < door.half_width
}

fn on_deck(game: &Expedition) -> Value {
    let trip = game.view().crossing;
    let boat = trip.boat(game.map().seed);
    let mut data = frame(game);
    data["phase"] = json!(trip.station());
    data["boat_x"] = json!(boat.x);
    data["boat_z"] = json!(boat.z);
    data
}

pub fn landing(root: &Path) {
    let mut game = Expedition::new(7);
    let mut walk = Walk::route(game.map(), false);
    game.join(0);
    let initial = on_deck(&game);
    let mut steps = Vec::new();
    for _ in 0..30 * HZ {
        let input = walk.next(game.view(), 0);
        assert!(input.valid());
        game.step([Some(input), None, None, None]);
        steps.push(json!({"input":input, "expected":on_deck(&game)}));
        let v = game.view();
        if v.crossing.shore() && v.players[0].body.pos.z >= wire::inlet::site(7).landing.z {
            break;
        }
    }
    assert!(game.view().crossing.shore());
    assert!(game.view().players[0].body.pos.z >= wire::inlet::site(7).landing.z);
    let mut out = BufWriter::new(File::create(root.join("landing-v1.json")).unwrap());
    write!(out, "{{\"schema\":1,\"base\":\"{BASE}\",\"seed\":\"7\",\"hz\":{HZ},\"initial\":{initial},\"steps\":[\n").unwrap();
    for (i, row) in steps.iter().enumerate() {
        let sep = if i + 1 == steps.len() { "" } else { "," };
        writeln!(out, "{row}{sep}").unwrap();
    }
    writeln!(out, "]}}").unwrap();
}

pub fn record(root: &Path, seed: u64) {
    let mut log = Log {
        root,
        commands: BufWriter::new(File::create(root.join("inputs.ndjson")).unwrap()),
        moments: BTreeMap::new(),
    };
    let mut game = Expedition::new(seed);
    let mut loot = Vec::new();
    game.join(0);
    for leg in 0..2 {
        let island = game.map().seed;
        let site = valley::lock::site(island);
        let gate = valley::gates(island)[0];
        assert_eq!(game.view().run, leg);
        assert!(flagship::aboard(island, game.view().players[0].body.pos));
        assert!(!game.view().won && !game.view().found && game.view().crossing.ship());
        assert_eq!(game.view().hold.recent().collect::<Vec<_>>(), loot);
        log.reload(&mut game, "start");
        let mut walk = Walk::route(game.map(), false);
        for _ in 0..DAY {
            let old = game.view().players[0].body.pos;
            let glass = game.view().cargo.item.pos;
            let input = walk.next(game.view(), 0);
            assert!(input.seq > game.view().players[0].ack);
            log.step(&mut game, input);
            let v = game.view();
            assert!(!v.wipe);
            assert_eq!(v.hold.count(), leg + u32::from(v.won));
            let trip = v.crossing;
            let at = v.players[0].body.pos;
            let carrying = v.cargo.grip.held_by(0);
            let marks = [
                (
                    "outbound",
                    trip.moving() && !trip.sailing_home() && trip.station() == u64::from(HZ),
                ),
                ("lifting", !v.lock.caught && v.lock.lift > 0.05),
                ("caught", v.lock.caught),
                ("opening", trip.lid > 1 && !trip.open()),
                ("loaded", carrying),
                ("shortcut", carrying && crossed(site.shortcut, old, at)),
                (
                    "cargo-through",
                    carrying && crossed(site.shortcut, glass, v.cargo.item.pos),
                ),
                ("exit", carrying && crossed(gate, old, at)),
                (
                    "return",
                    carrying
                        && trip.sailing_home()
                        && trip.station() + u64::from(HZ) == harbor::ARRIVAL,
                ),
                ("stowing", matches!(v.cargo.grip, harbor::Grip::Stowing(0))),
                ("banked", v.won),
            ];
            for (label, now) in marks {
                if now {
                    log.reload(&mut game, label);
                }
            }
            if game.view().won {
                break;
            }
        }
        for label in [
            "outbound",
            "lifting",
            "caught",
            "opening",
            "loaded",
            "shortcut",
            "cargo-through",
            "exit",
            "return",
            "stowing",
            "banked",
        ] {
            assert!(
                log.moments.contains_key(&format!("{leg}-{label}")),
                "{island}: {label}"
            );
        }
        assert_eq!(game.view().cargo.grip, harbor::Grip::Secured);
        assert!(game.view().cargo.item.pos.dist(flagship::cradle(island)) < 0.14);
        loot.push(island);
        let repeated = press(game.view(), Action::Use);
        log.step(&mut game, repeated);
        log.step(&mut game, repeated);
        assert_eq!(game.view().hold.count(), leg + 1);
        log.command(&json!({"leave":0}));
        game.leave(0);
        log.reload(&mut game, "offline");
        log.command(&json!({"join":0}));
        game.join(0);
        assert!(game.view().players[0].trophy);
        assert_eq!(game.view().hold.recent().collect::<Vec<_>>(), loot);
        if leg == 0 {
            let depart = press(game.view(), Action::New);
            log.step(&mut game, depart);
            log.reload(&mut game, "transferred");
            log.step(&mut game, depart);
            assert_ne!(game.map().seed, island);
            assert_eq!(game.view().run, 1);
        }
    }
    write(
        root,
        "voyage-v1.json",
        json!({
            "schema":1, "base":BASE, "seed":seed.to_string(), "hz":HZ, "moments":log.moments,
            "final":state(&game)
        }),
    );
}

pub fn replay(root: &Path) {
    let bytes = fs::read(root.join("voyage-v1.json")).unwrap();
    let mut expected: Value = serde_json::from_slice(&bytes).unwrap();
    let mut game = Expedition::new(expected["seed"].as_str().unwrap().parse().unwrap());
    game.join(0);
    let mut checked = BTreeMap::new();
    for line in BufReader::new(File::open(root.join("inputs.ndjson")).unwrap()).lines() {
        let text = line.unwrap();
        let op: Value = serde_json::from_str(&text).unwrap();
        if let Some(id) = op["reload"].as_str() {
            let current = state(&game);
            assert_eq!(current["blake3"], expected["moments"][id]["blake3"], "{id}");
            assert!(checked.insert(id.to_string(), current).is_none());
            game = Expedition::restore(&game.checkpoint()).unwrap();
        } else if op["join"] == 0 {
            game.join(0);
        } else if op["leave"] == 0 {
            game.leave(0);
        } else {
            let command: Input = serde_json::from_str(&text).unwrap();
            assert!(command.valid());
            game.step([Some(command), None, None, None]);
        }
    }
    // Compare canonical output bytes. Parsing a displayed f32 through JSON f64
    // can introduce an unrelated single bit of extra precision.
    expected["moments"] = json!(checked);
    expected["final"] = state(&game);
    let mut actual = serde_json::to_vec_pretty(&expected).unwrap();
    actual.push(b'\n');
    assert!(
        actual == bytes,
        "replayed states differ from the recorded voyage"
    );
}
