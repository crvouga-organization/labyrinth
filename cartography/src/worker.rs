//! A proposal owns the same immutable, process-wide terrain readers as play.
//! Discard the whole process when a downstream constraint rejects the site.
//! No provisional chart, save, ticket or room registration reaches disk.
use crate::{Chart, chart, recipes};
use std::{
    env,
    io::{BufRead, BufReader, Read, Write},
    process::{Command, Stdio},
};

// One plan for each leg. Even plans choose the best rated landing, odd ones
// close that landing to test an alternative on identical terrain.
pub(super) type Choice = [u8; 2];
const PLANS: u8 = 6;
pub(super) struct Request {
    pub id: u64,
    pub stage: String,
}

pub fn survey(mut args: impl Iterator<Item = String>) -> Result<(), String> {
    let mut next = || args.next().ok_or("Incomplete island survey request");
    let seed = next()?.parse().map_err(|_| "Invalid seed")?;
    let choices: Choice = [
        next()?.parse().map_err(|_| "Invalid landing")?,
        next()?.parse().map_err(|_| "Invalid landing")?,
    ];
    if args.next().is_some() || choices.iter().any(|&i| i >= PLANS) {
        return Err("Invalid island survey request".into());
    }
    let chart = Chart::begin(seed)?;
    match recipes::compile(chart, choices)? {
        Some(Request { id, stage }) => println!("UNFIT {id} {stage}"),
        None => {
            let bytes = chart.encode()?;
            let mut out = std::io::stdout().lock();
            writeln!(out, "CHART {}", bytes.len())
                .and_then(|()| out.write_all(&bytes))
                .map_err(|e| e.to_string())?;
        }
    }
    Ok(())
}

enum Outcome {
    Complete(Vec<u8>),
    Replan(Request),
}

fn receive(input: impl Read, progress: &impl Fn(&str)) -> Result<Outcome, String> {
    let mut stream = BufReader::new(input);
    let mut line = String::new();
    loop {
        line.clear();
        if stream.read_line(&mut line).map_err(|e| e.to_string())? == 0 {
            return Err("The island survey stopped before it finished. Nothing was saved.".into());
        }
        let line = line.trim_end();
        if let Some(message) = line.strip_prefix("STEP ") {
            progress(message);
            continue;
        }
        if let Some(value) = line.strip_prefix("UNFIT ")
            && let Some((id, stage)) = value.split_once(' ')
            && let Ok(id) = id.parse()
        {
            return Ok(Outcome::Replan(Request {
                id,
                stage: stage.into(),
            }));
        }
        if let Some(value) = line.strip_prefix("CHART ")
            && let Ok(length) = value.parse::<usize>()
            && (1..=chart::MAX_BYTES).contains(&length)
        {
            let mut bytes = vec![0; length];
            stream.read_exact(&mut bytes).map_err(|e| e.to_string())?;
            return Ok(Outcome::Complete(bytes));
        }
        return Err("Unexpected response from the island survey".into());
    }
}

pub(super) fn generate(seed: u64, progress: impl Fn(&str)) -> Result<Vec<u8>, String> {
    let exe = env::current_exe().map_err(|e| e.to_string())?;
    let mut choices: Choice = [0, 0];
    loop {
        let mut worker = Command::new(&exe)
            .arg("--survey-world")
            .arg(seed.to_string())
            .args(choices.map(|v| v.to_string()))
            .env_remove("LABYRINTH_STORE")
            .env_remove("LABYRINTH_SEED")
            .stdin(Stdio::null())
            .stdout(Stdio::piped())
            .spawn()
            .map_err(|e| format!("Could not start the island survey. {e}"))?;
        let outcome = receive(worker.stdout.take().unwrap(), &progress);
        let status = worker.wait().map_err(|e| e.to_string())?;
        let outcome = outcome?;
        if !status.success() {
            return Err(format!(
                "Island survey stopped ({status}). Nothing was saved."
            ));
        }
        match outcome {
            Outcome::Complete(bytes) => {
                let chart = Chart::decode(&bytes)?;
                if chart.seed != seed {
                    return Err("Survey returned a different voyage".into());
                }
                chart::mount(chart)?;
                return Ok(bytes);
            }
            Outcome::Replan(Request { id, stage }) => {
                if id != seed && id != seed.wrapping_add(1) {
                    return Err("Survey rejected an unknown island".into());
                }
                let plan = &mut choices[usize::from(id != seed)];
                // If no harbor fits this land budget there is no top-ranked
                // site to exclude. Increase the scale before replanning.
                *plan += if stage == "inlet" && *plan % 2 == 0 {
                    2
                } else {
                    1
                };
                eprintln!("Island {id} failed {stage} feasibility, next proposal {plan}");
                if *plan >= PLANS {
                    return Err(format!(
                        "Seed {seed} could not fit a complete voyage on island {id} ({stage}). Nothing was saved."
                    ));
                }
                progress(if *plan % 2 == 1 {
                    "Looking for another sheltered landing"
                } else {
                    "Allowing more room for the labyrinth and countryside"
                });
            }
        }
    }
}
