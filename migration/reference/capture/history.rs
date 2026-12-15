//! Unit-test observer for the private baseline archive. Uses the release's own
//! historical writers and restore paths, never a player's files.
use super::*;
use scenario::Walk;
use std::{fmt::Write, fs, io::Cursor, path::Path};

// Measure boundaries in expanded bincode bytes, without searching for byte
// patterns. LROCK001 is a transport envelope around this representation.
fn inspect(root: &Path, name: &str, source: &[u8]) -> Expedition {
    fs::write(root.join(format!("{name}.bin")), source).unwrap();
    let expanded = World::unpack_terrain(source).unwrap();
    let mut input = Cursor::new(expanded.as_ref());
    let mut receipt = String::new();
    macro_rules! take {
        ($field:ident, $type:ty) => {{
            let start = input.position();
            let value: $type = bincode::deserialize_from(&mut input).unwrap();
            writeln!(
                receipt,
                "range {} {} {}",
                stringify!($field),
                start,
                input.position()
            )
            .unwrap();
            value
        }};
    }
    let version = take!(revision, u32);
    let draw = take!(layout, Layout).seed;
    take!(rules, Rules);
    take!(physics, World);
    take!(view, View);
    take!(crop_fear_bleed, (u16, u16, [u16; MAX]));
    take!(occupied, [bool; MAX]);
    match version {
        1 => (),
        2..=4 => {
            take!(village, domain::village::LegacyVillage);
        }
        5..=8 => {
            take!(village, domain::village::InlandVillage);
        }
        9 => {
            take!(village, domain::village::VillageV9);
        }
        10..=VERSION => {
            take!(village, domain::village::Village);
        }
        _ => panic!("unsupported revision"),
    }
    let early = version == 4 && input.position() == expanded.len() as u64;
    if (4..9).contains(&version) && !early {
        take!(flock, domain::flock::LegacyFlock);
    } else if version >= 9 {
        take!(flock, domain::flock::Flock);
    }
    if version >= 6 {
        take!(won, bool);
    }
    if version >= 8 {
        take!(grip, harbor::Grip);
    }
    if version >= 12 {
        take!(survey, worlds::Signature);
    }
    if version >= 13 {
        take!(crossing, voyage::Crossing);
        take!(hold, voyage::Hold);
        take!(stock, Option<domain::stock::Flock>);
        take!(spent, [u8; MAX]);
    }
    assert_eq!(input.position(), expanded.len() as u64);
    let game = Expedition::restore(source).unwrap();
    let checkpoint = game.checkpoint();
    let mut resumed = Expedition::restore(&checkpoint).unwrap();
    assert!(resumed.checkpoint() == checkpoint);
    let mask = |bits: [bool; MAX]| {
        bits.into_iter()
            .enumerate()
            .fold(0u8, |a, (i, on)| a | ((on as u8) << i))
    };
    let view = game.view();
    writeln!(
        receipt,
        "version {version}\ndraw {draw}\nseed {}",
        game.map.seed
    )
    .unwrap();
    writeln!(
        receipt,
        "tick {}\nclock {}\nrun {}",
        view.tick, view.clock, view.run
    )
    .unwrap();
    writeln!(
        receipt,
        "trophies {}\nonline {}\nparticipants {}",
        mask(view.players.map(|p| p.trophy)),
        mask(view.players.map(|p| p.online)),
        mask(game.occupied)
    )
    .unwrap();
    writeln!(
        receipt,
        "grip {:?}\nhold {}\nphase {}",
        view.cargo.grip,
        view.hold.count(),
        view.crossing.station()
    )
    .unwrap();
    writeln!(receipt, "restored_blake3 {}", game.hash()).unwrap();
    resumed.step([None; MAX]);
    writeln!(receipt, "one_tick_blake3 {}", resumed.hash()).unwrap();
    fs::write(root.join(format!("{name}.txt")), receipt).unwrap();
    let mut trailing = source.to_vec();
    trailing.push(0);
    assert!(Expedition::restore(&trailing).is_err());
    assert!(Expedition::restore(&source[..source.len() - 1]).is_err());
    game
}

fn passenger(root: &Path) {
    let mut game = Expedition::new(7);
    let mut lead = Walk::route(game.map(), false);
    let mut guest = Walk::escort(game.map(), 1);
    game.join(0);
    game.join(1);
    let mut left = None;
    for _ in 0..30 * HZ {
        let v = game.view();
        let a = lead.next(v, 0);
        let b = v.players[1].online.then(|| guest.next(v, 1));
        assert!(a.valid() && b.is_none_or(|b| b.valid()));
        game.step([Some(a), b, None, None]);
        let v = game.view();
        let boat = v.crossing.boat(7);
        let who = v.players[1].body;
        if v.crossing.station() == u64::from(HZ) {
            assert!(harbor::aboard(who.pos, boat));
            left = Some(who.pos - boat);
            game.leave(1);
        } else if v.crossing.station() == 3 * u64::from(HZ) {
            assert!(!v.players[1].online);
            assert!((who.pos - boat).dist(left.unwrap()) < 0.001);
            game = inspect(root, "passenger", &game.checkpoint());
            game.join(1);
        } else if v.crossing.shore() {
            assert!(v.players[1].online && harbor::aboard(who.pos, boat));
            return;
        }
    }
    panic!("passenger failed to reach the quay");
}

#[test]
fn capture() {
    let dest = std::env::var_os("REFERENCE_OUT").unwrap();
    let root = Path::new(&dest);
    let original = fs::read(root.join("historical.bin")).unwrap();
    let old = inspect(root, "historical", &original);
    assert_eq!(old.occupied, [true; MAX]);
    for revision in 1..=VERSION {
        let mut game = Expedition::fixture_at(7, 0, inlet::site(7).landing, 0.31);
        game.join(0);
        game.village = domain::village::Village::on_street(7);
        for _ in 0..95 {
            game.step([None; MAX]);
        }
        game.version = revision;
        if revision < 12 {
            game.map.seed = 39; // The old room draw resolves to 7.
        }
        if revision == 7 {
            game.view.players[0].trophy = true;
            game.view.won = true;
            game.view.found = true;
        }
        let bytes = if revision == 1 {
            bincode::serialize(&game).unwrap()
        } else {
            game.checkpoint()
        };
        let restored = inspect(root, &format!("synthetic-{revision:02}"), &bytes);
        assert_eq!(restored.map.seed, 7);
        if revision == 4 {
            let n =
                bincode::serialized_size(&domain::flock::LegacyFlock::from(&game.flock)).unwrap();
            let boundary = bytes.len() - n as usize;
            inspect(root, "early-04", &bytes[..boundary]);
            assert!(Expedition::restore(&bytes[..boundary + 1]).is_err());
        }
        if revision == 7 {
            assert!(!restored.view.won && restored.view.players[0].trophy);
        }
    }
    passenger(root);
    let rock = regrowth::all(0)
        .iter()
        .find(|tree| tree.model >= regrowth::ROCK)
        .unwrap();
    let mut game = Expedition::fixture_at(0, 0, rock.pos, 0.);
    game.join(0);
    game.step([None; MAX]);
    let bytes = game.checkpoint();
    assert!(bytes.starts_with(b"LROCK001"));
    inspect(root, "outcrop", &bytes);
    let mut game = Expedition::new(7);
    game.join(0);
    let mut walk = Walk::route(game.map(), false);
    let mut stowing = false;
    for _ in 0..DAY {
        let command = walk.next(game.view(), 0);
        assert!(command.valid());
        game.step([Some(command), None, None, None]);
        if !stowing && game.view.cargo.grip == harbor::Grip::Stowing(0) {
            inspect(root, "stowing", &game.checkpoint());
            stowing = true;
        }
        if game.view.won {
            break;
        }
    }
    assert!(stowing && game.view.won);
    inspect(root, "banked", &game.checkpoint());
    game.version = 12;
    let restored = inspect(root, "paid-12", &game.checkpoint());
    assert!(restored.view.won);
    assert_eq!(restored.view.hold.recent().collect::<Vec<_>>(), [7]);
}
