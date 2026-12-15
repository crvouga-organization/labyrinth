use serde::{Deserialize, Serialize};
use serde_json::json;
use sim::Expedition;
use std::{env, fs, net::TcpListener, process::Command, thread};
use wire::*;
mod still;
mod tuning;
mod witness;
#[derive(Serialize, Deserialize)]
struct Trace {
    version: u32,
    seed: u64,
    #[serde(default, skip_serializing_if = "Option::is_none")]
    variant: Option<String>,
    commands: Vec<(Input, String)>,
}
fn route(mut args: impl Iterator<Item = String>) -> Result<(bool, Option<String>)> {
    let first = args.next();
    let (fruit, variant) = match first.as_deref() {
        None => (false, None),
        Some("barrel" | "fruit") => (first.as_deref() == Some("fruit"), args.next()),
        Some(id) if id.contains('.') => (false, first),
        Some(other) => return Err(format!("unknown route {other}. Use barrel or fruit").into()),
    };
    if let Some(extra) = args.next() {
        return Err(format!(
            "unexpected {extra}. Use cargo xtask sim 7 [barrel|fruit] [namespace.name]"
        )
        .into());
    }
    Ok((fruit, variant))
}
fn trace(seed: u64, fruit: bool, variant: Option<String>, packs: &[(&str, &str)]) -> Result<Trace> {
    worlds::try_slot(seed)?;
    let mut w = Expedition::configured(seed, domain::Rules::select(packs, variant.as_deref())?);
    w.join(0);
    let mut walk = scenario::Walk::route(w.map(), fruit);
    let mut commands = vec![];
    while !walk.done() && w.view().tick < u64::from(scenario::VOYAGE_TICKS) {
        let input = walk.next(w.view(), 0);
        w.step([Some(input), None, None, None]);
        commands.push((input, w.hash()));
    }
    if !walk.done() || !w.view().found || !w.view().latched || !w.view().won {
        return Err(format!(
            "failed step {} at {:?}, repeat cargo xtask sim {seed} {} {}",
            walk.index,
            w.view(),
            if fruit { "fruit" } else { "barrel" },
            variant.as_deref().unwrap_or_default()
        )
        .into());
    }
    Ok(Trace {
        version: VERSION,
        seed,
        variant,
        commands,
    })
}
fn replay(t: &Trace, packs: &[(&str, &str)]) -> Result<()> {
    if t.version != VERSION {
        return Err("trace revision mismatch".into());
    }
    worlds::try_slot(t.seed)?;
    let mut w = Expedition::configured(t.seed, domain::Rules::select(packs, t.variant.as_deref())?);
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
        json!({"source":"synthetic","version":VERSION,"seed":t.seed,"variant":t.variant,"ticks":w.view().tick,"hash":w.hash(),"latched":w.view().latched,"home":w.view().won})
    );
    Ok(())
}
fn main() -> Result<()> {
    fs::create_dir_all(".local/photos")?;
    let mut args = env::args().skip(1);
    let command = args.next().unwrap_or_default();
    // Keep edit/test builds light, but play on the shipping profile by default.
    if cfg!(debug_assertions)
        && matches!(command.as_str(), "play" | "four" | "capture")
        && env::var("LAB_FAST_DEV").as_deref() != Ok("1")
        && env::var_os("LAB_CLIENT_PREBUILT").is_none()
    {
        let status = Command::new(env!("CARGO"))
            .args(["run", "--locked", "--release", "-q", "-p", "tools", "--"])
            .args(env::args_os().skip(1))
            .status()?;
        return if status.success() {
            Ok(())
        } else {
            Err("native session failed".into())
        };
    }
    let arg = args.next().unwrap_or_else(|| "7".into());
    // A custom chart may use the same integer as a bundled world. Never
    // borrow a different world's checkpoint or ticket on a development run.
    let profile = if matches!(command.as_str(), "play" | "four") {
        let seed: u64 = arg.parse()?;
        if let Some(dir) = env::var_os("LAB_ISLAND") {
            let selected = chart::active()?.ok_or("missing island chart")?;
            if selected.seed != seed {
                return Err(format!("This chart starts at seed {}.", selected.seed).into());
            }
            std::path::PathBuf::from(dir).join("island")
        } else {
            std::path::Path::new(".local").join(seed.to_string())
        }
    } else {
        std::path::PathBuf::new()
    };
    if matches!(
        command.as_str(),
        "watch-from"
            | "observe"
            | "last-turn"
            | "dusk-return"
            | "sim"
            | "capture"
            | "preview"
            | "still"
    ) || (matches!(command.as_str(), "play" | "four")
        && !profile.with_extension("save").exists())
    {
        worlds::try_slot(arg.parse()?)?;
    }
    match command.as_str() {
        "worlds" => {
            let ids = worlds::catalog()?;
            println!("{}", json!({"ids":ids.iter().map(u64::to_string).collect::<Vec<_>>(),"count":ids.len()}));
        }
        "observe" => {
            let pose = args.next().ok_or("expected farm, fold, cradle, chest or hold")?;
            if let Some(extra) = args.next() {
                return Err(format!("unexpected argument {extra} for observe").into());
            }
            witness::observe(arg.parse()?, &pose)?;
        }
        "watch-from" => witness::watch_from(arg.parse()?, args.next().ok_or("missing start second")?.parse()?)?,
        "last-turn" => still::last_turn(arg.parse()?)?,
        "dusk-return" => still::dusk_return(arg.parse()?)?,
        "sim" => {
            let (fruit, variant) = route(args)?;
            let t = trace(arg.parse()?, fruit, variant, domain::PACKS)?;
            fs::write(format!(".local/{arg}.json"), serde_json::to_vec(&t)?)?;
            replay(&t, domain::PACKS)?
        }
        "replay" => {
            if let Some(extra) = args.next() {
                return Err(format!("unexpected {extra}. Replay uses the recorded route and variant").into());
            }
            let t = serde_json::from_slice(&fs::read(format!(".local/{arg}.json"))?)?;
            replay(&t, domain::PACKS)?
        }
        "play" | "four" | "capture" | "preview" | "still" => {
            let persist = matches!(command.as_str(), "play" | "four");
            let pose = if command == "still" {
                args.next().unwrap_or("yard".into())
            } else {
                String::new()
            };
            let night = command == "still" && match args.next().as_deref() {
                Some("night") => true,
                Some("day") | None => false,
                Some(other) => return Err(format!("unknown light {other}. Use day or night").into()),
            };
            // Resolve a variant before launching Cargo or opening a window.
            let selected = if command == "preview" {
                args.next().map(|id| domain::Rules::select(domain::PACKS, Some(&id))).transpose()?
            } else {
                None
            };
            let mode = match command.as_str() {
                "capture" => args.next().unwrap_or("walk".into()),
                "still" if matches!(pose.as_str(),"quiet"|"call") || witness::supported(&pose) => "photo-witness".into(),
                "still" if matches!(pose.as_str(),"overview"|"basin"|"plan") => format!("photo-{pose}"),
                "preview" if selected.is_some() => String::new(),
                "preview" | "still" => "photo".into(),
                _ => String::new(),
            };
            if let Some(extra) = args.next() {
                return Err(format!("unexpected argument {extra} for {command}").into());
            }
            if env::var_os("LAB_CLIENT_PREBUILT").is_none() {
                let status = Command::new(env!("CARGO"))
                    .args(["build", "--locked", "-p", "client"])
                    .args((!cfg!(debug_assertions)).then_some("--release"))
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
                server::Room::preview(arg.parse()?, selected.unwrap_or_else(domain::Rules::load))
            } else if mode.contains("night") {
                server::Room::capture(arg.parse()?, NIGHT + 120)
            } else if mode.contains("dusk") {
                server::Room::capture(arg.parse()?, DUSK - 200)
            } else {
                server::Room::open(
                    arg.parse()?,
                    persist.then(|| profile.with_extension("save")),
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
                    let mut path = profile.as_os_str().to_owned();
                    path.push(format!("-{i}.ticket"));
                    cmd.arg(path);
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
            "cargo xtask {play|four|preview|capture|still|observe|sim|replay} [seed] [mode] or cargo xtask packs"
                .into(),
        ),
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn rejects_mistyped_or_extra_route_arguments() {
        assert!(route(["fruti".into()].into_iter()).is_err());
        assert!(route(["fruit".into(), "test.pack".into(), "extra".into()].into_iter()).is_err());
        assert_eq!(route(std::iter::empty()).unwrap(), (false, None));
    }

    #[test]
    fn replay_reselects_the_recorded_variant_and_detects_changes() -> Result<()> {
        let mut packs = domain::PACKS.to_vec();
        packs.push((
            "fixture",
            r#"{"id":"test.orchard","variant":true,"gadget":{"scent_m":11,"drop_m":1.22}}"#,
        ));
        let (fruit, id) = route(["fruit".into(), "test.orchard".into()].into_iter())?;
        let t = trace(7, fruit, id, &packs)?;
        let restored: Trace = serde_json::from_slice(&serde_json::to_vec(&t)?)?;
        assert_eq!(restored.variant.as_deref(), Some("test.orchard"));
        replay(&restored, &packs)?;
        assert!(
            replay(&restored, domain::PACKS)
                .unwrap_err()
                .to_string()
                .contains("unknown variant")
        );
        packs.last_mut().unwrap().1 =
            r#"{"id":"test.orchard","variant":true,"gadget":{"scent_m":12,"drop_m":1.22}}"#;
        assert!(
            replay(&restored, &packs)
                .unwrap_err()
                .to_string()
                .contains("first divergent tick 1 ")
        );
        Ok(())
    }
}
