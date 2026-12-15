use serde::{Deserialize, Serialize};
use serde_json::json;
use sim::Expedition;
use std::{env, fs, net::TcpListener, process::Command, thread};
use wire::*;
mod still;
mod tuning;
#[derive(Serialize, Deserialize)]
struct Trace {
    version: u32,
    seed: u64,
    commands: Vec<(Input, String)>,
}
fn trace(seed: u64, fruit: bool) -> Result<Trace> {
    let mut w = Expedition::new(seed);
    w.join(0);
    let mut walk = scenario::Walk::route(w.map(), fruit);
    let mut commands = vec![];
    while !walk.done() && w.view().tick < 2000 {
        let input = walk.next(w.view(), 0);
        w.step([Some(input), None, None, None]);
        commands.push((input, w.hash()));
    }
    if !walk.done()
        || !w.view().won
        || !w.view().latched
        || w.view().players[0].body.pos.len() > 0.24
    {
        return Err(format!(
            "failed step {} at {:?}, repeat cargo xtask sim {seed} {}",
            walk.index,
            w.view(),
            if fruit { "fruit" } else { "" }
        )
        .into());
    }
    Ok(Trace {
        version: VERSION,
        seed,
        commands,
    })
}
fn replay(t: &Trace) -> Result<()> {
    if t.version != VERSION {
        return Err("trace revision mismatch".into());
    }
    let mut w = Expedition::new(t.seed);
    w.join(0);
    for (i, (c, expected)) in t.commands.iter().enumerate() {
        if i == 340 {
            w = Expedition::restore(&w.checkpoint())?
        }
        w.step([Some(*c), None, None, None]);
        let hash = w.hash();
        if &hash != expected {
            return Err(format!(
                "first divergent tick {} expected {expected} found {hash}",
                i + 1
            )
            .into());
        }
    }
    println!(
        "{}",
        json!({"source":"synthetic","version":VERSION,"seed":t.seed,"ticks":w.view().tick,"hash":w.hash(),"latched":w.view().latched,"home":w.view().players[0].body.pos.len()<0.25})
    );
    Ok(())
}
fn main() -> Result<()> {
    fs::create_dir_all(".local/photos")?;
    let mut args = env::args().skip(1);
    let command = args.next().unwrap_or_default();
    let arg = args.next().unwrap_or_else(|| "7".into());
    match command.as_str() {
        "sim" => {
            let t = trace(arg.parse()?, args.next().as_deref() == Some("fruit"))?;
            fs::write(format!(".local/{arg}.json"), serde_json::to_vec(&t)?)?;
            replay(&t)?
        }
        "replay" => replay(&serde_json::from_slice(&fs::read(format!(
            ".local/{arg}.json"
        ))?)?)?,
        "play" | "four" | "capture" | "preview" | "still" => {
            let persist = matches!(command.as_str(), "play" | "four");
            let pose = if command == "still" {
                args.next().unwrap_or("yard".into())
            } else {
                String::new()
            };
            let night = command == "still" && args.next().as_deref() == Some("night");
            let mode = match command.as_str() {
                "capture" => args.next().unwrap_or("walk".into()),
                "preview" | "still" => "photo".into(),
                _ => String::new(),
            };
            if env::var_os("LAB_CLIENT_PREBUILT").is_none() {
                let status = Command::new(env!("CARGO"))
                    .args(["build", "--locked", "-p", "client"])
                    .status()?;
                if !status.success() {
                    return Err("client build failed".into());
                }
            }
            let listener = TcpListener::bind("127.0.0.1:0")?;
            let addr = listener.local_addr()?.to_string();
            let mut room = if command == "still" {
                still::room(arg.parse()?, &pose, night)?
            } else if command == "preview" {
                let variant = args.next();
                let selected = domain::Rules::select(domain::PACKS, variant.as_deref())?;
                server::Room::preview(arg.parse()?, selected)
            } else if mode.contains("night") {
                server::Room::capture(arg.parse()?, NIGHT + 120)
            } else if mode.contains("dusk") {
                server::Room::capture(arg.parse()?, DUSK - 200)
            } else {
                server::Room::open(
                    arg.parse()?,
                    persist.then(|| format!(".local/{arg}.save").into()),
                )?
            };
            if persist && env::var_os("LAB_DEV").is_some() {
                room.development(tuning::watch());
            }
            thread::spawn(move || server::serve(listener, room, None).expect("room stopped"));
            let exe =
                env::current_exe()?.with_file_name(format!("client{}", env::consts::EXE_SUFFIX));
            let mut clients = vec![];
            for i in 0..if command == "four" { 4 } else { 1 } {
                let mut cmd = Command::new(&exe);
                cmd.arg(&addr).arg(&mode);
                if command == "still" {
                    let light = if night { "night" } else { "day" };
                    cmd.env(
                        "LAB_STILL",
                        format!(".local/photos/{arg}-{pose}-{light}.png"),
                    );
                }
                if persist {
                    cmd.arg(format!(".local/{arg}-{i}.ticket"));
                }
                clients.push(cmd.spawn()?);
            }
            for mut c in clients {
                if !c.wait()?.success() {
                    return Err("player process failed".into());
                }
            }
            thread::sleep(std::time::Duration::from_millis(100));
        }
        "packs" => {
            let _ = domain::Rules::load();
            println!(
                "{}",
                json!({"validated":domain::PACKS.iter().map(|p|p.0).collect::<Vec<_>>()})
            )
        }
        _ => return Err(
            "cargo xtask {play|four|preview|capture|sim|replay} [seed] [mode] or cargo xtask packs"
                .into(),
        ),
    }
    Ok(())
}
