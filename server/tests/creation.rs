//! Opt-in cold creation test. Use a fresh seed by default, print it before
//! surveying, and preserve that exact input when a proposal is rejected.
use net::Client;
use std::{
    env, fs,
    io::{BufRead, BufReader},
    path::{Path, PathBuf},
    process::{Command, Output, Stdio},
    time::Instant,
};
use wire::{
    Input, Result,
    chart::{self, Chart},
    worlds,
};

struct Scratch(PathBuf);
impl Drop for Scratch {
    fn drop(&mut self) {
        let _ = fs::remove_dir_all(&self.0);
    }
}

fn server() -> Command {
    let mut c = Command::new(env!("CARGO_BIN_EXE_server"));
    for name in [
        "LAB_ISLAND",
        "LAB_CONTENT",
        "LABYRINTH_STORE",
        "LABYRINTH_SEED",
    ] {
        c.env_remove(name);
    }
    c
}

fn create(seed: u64, dir: &Path, success: bool) -> Result<Output> {
    let start = Instant::now();
    let out = server()
        .arg("--create-world")
        .arg(seed.to_string())
        .arg(dir)
        .output()?;
    eprintln!(
        "seed {seed}, survey {:?}, expected success {success}",
        start.elapsed()
    );
    assert_eq!(
        out.status.success(),
        success,
        "{}",
        String::from_utf8_lossy(&out.stderr)
    );
    Ok(out)
}

fn visit(seed: u64, dir: &Path, token: u128, tick: u64) -> Result<(u128, u64)> {
    let mut room = server()
        .args(["127.0.0.1:0", &seed.to_string()])
        .arg(dir.join("expedition.save"))
        .env("LAB_ISLAND", dir)
        .env("LAB_DESKTOP_PIPE", "1")
        .env("LAB_DESKTOP_WORLD_ID", "1")
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .spawn()?;
    let mut address = String::new();
    BufReader::new(room.stdout.take().unwrap()).read_line(&mut address)?;
    assert!(address.starts_with("127.0.0.1:"));
    let mut first = Client::join(address.trim(), token)?;
    assert_eq!((first.id, first.map.seed), (0, seed));
    assert!(first.view.tick >= tick);
    if token != 0 {
        assert_eq!(first.token, token);
    }
    let mut ack = first.view.players[first.id].ack;
    for _ in 0..4 {
        ack += 1;
        first.exchange(Input {
            seq: ack,
            ..Default::default()
        })?;
        assert_eq!(first.view.players[first.id].ack, ack);
    }
    assert!(first.view.tick > tick);
    let state = (first.token, first.view.tick);
    first.close()?;
    drop(room.stdin.take());
    assert!(room.wait()?.success());
    assert!(dir.join("expedition.save").is_file());
    Ok(state)
}

#[test]
#[ignore = "generate two independent charts, restore the guest and complete both landfalls"]
fn survey_one_unseen_seed_twice() -> Result<()> {
    let seed = match env::var("LAB_TEST_SEED") {
        Ok(text) => text.parse::<u64>()?,
        Err(_) => {
            let mut bytes = [0; 8];
            getrandom::fill(&mut bytes).map_err(|_| "no test entropy")?;
            u64::from_le_bytes(bytes) | (1 << 63)
        }
    };
    eprintln!("LAB_TEST_SEED={seed}, generator {}", chart::GENERATION);
    let path = env::temp_dir().join(format!("labyrinth-survey-{}-{seed}", std::process::id()));
    fs::create_dir(&path)?;
    let scratch = Scratch(path);
    let (a, b) = (scratch.0.join("first"), scratch.0.join("replay"));
    create(seed, &a, true)?;
    create(seed, &b, true)?;
    let data = fs::read(a.join(chart::FILE))?;
    assert!(
        data == fs::read(b.join(chart::FILE))?,
        "non-repeatable survey"
    );
    let seen = Chart::decode(&data)?;
    assert_eq!(seen.seed, seed);
    let cached = create(seed, &a, true)?;
    assert!(cached.stdout.starts_with(b"Reopening"));
    create(seed.wrapping_add(1), &a, false)?;
    assert!(data == fs::read(a.join(chart::FILE))?);
    let mut damaged = data;
    damaged[20] ^= 1;
    fs::write(b.join(chart::FILE), &damaged)?;
    create(seed, &b, false)?;
    assert!(
        damaged == fs::read(b.join(chart::FILE))?,
        "replaced a damaged save"
    );
    // The first connection has no chart. It must receive and validate the
    // authority's bytes before its seat exists. The second reuses that map.
    assert!(chart::selected()?.is_none());
    let (ticket, tick) = visit(seed, &a, 0, 0)?;
    assert_eq!(worlds::signature(), seen.signature());
    assert_eq!(worlds::installed().len(), 2);
    let next = seed.wrapping_add(1);
    assert!(worlds::try_slot(seed).is_ok() && worlds::try_slot(next).is_ok());
    assert!(worlds::try_slot(seed.wrapping_add(32)).is_err());
    visit(seed, &a, ticket, tick)?;

    // Verification uses normal actions. A failed walk never feeds back into
    // the terrain or selects another world.
    for id in [seed, next] {
        let mut world = sim::Expedition::try_new(id)?;
        world.join(0);
        let mut walk = scenario::Walk::route(world.map(), false);
        // Gates close at night. The road and boat can still bring cargo
        // home after sunset. Finish before the next day's opening.
        for _ in 0..wire::DAY {
            let command = walk.next(world.view(), 0);
            world.step([Some(command), None, None, None]);
            if world.view().won {
                break;
            }
        }
        assert!(
            world.view().won,
            "island {id} stalled at {:?}",
            walk.pending()
        );
        eprintln!(
            "island {id}, treasure secured at tick {}",
            world.view().tick
        );
    }
    Ok(())
}
