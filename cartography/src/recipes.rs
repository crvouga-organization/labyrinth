//! Use the exact same physical models, acceptance constraints and art as the
//! release examples. Keep detailed survey output off the player progress feed.
#![allow(dead_code)] // Developer CLI and gallery functions live beside their recipes.
use wire::chart::{self, Chart};

fn report(args: std::fmt::Arguments<'_>) {
    if std::env::var_os("LAB_SURVEY_LOG").is_some() {
        std::eprintln!("{args}")
    }
}
macro_rules! println { ($($arg:tt)*) => { crate::recipes::report(format_args!($($arg)*)) }; }
macro_rules! eprintln { ($($arg:tt)*) => { crate::recipes::report(format_args!($($arg)*)) }; }

#[path = "../../wire/generators/basin/compile.rs"]
mod basin;
#[path = "../../client/generators/bedding/compile.rs"]
mod bedding;
#[path = "../../wire/generators/biome/compile.rs"]
mod biome;
#[path = "../../client/generators/climbers/compile.rs"]
mod climbers;
#[path = "../../wire/generators/commerce/compile.rs"]
mod commerce;
#[path = "../../client/generators/cropland/compile.rs"]
mod cropland;
#[path = "../../client/generators/daylight/compile.rs"]
mod daylight;
#[path = "../../client/generators/estuary/compile.rs"]
mod estuary;
#[path = "../../wire/generators/grove/compile.rs"]
mod grove;
#[path = "../../client/generators/harbor/compile.rs"]
mod harbor;
#[path = "../../wire/generators/haven/compile.rs"]
mod haven;
#[path = "../../wire/generators/husbandry/compile.rs"]
mod husbandry;
#[path = "../../wire/generators/inlet/compile.rs"]
mod inlet;
#[path = "../../wire/generators/lanes/compile.rs"]
mod lanes;
#[path = "../../client/generators/meadow/compile.rs"]
mod meadow;
#[path = "../../client/generators/mill/compile.rs"]
mod mill;
#[path = "../../wire/generators/millrace/compile.rs"]
mod millrace;
#[path = "../../client/generators/regrowth/compile.rs"]
mod regrowth;
#[path = "../../wire/generators/reserve/compile.rs"]
mod reserve;
#[path = "../../wire/generators/town/compile.rs"]
mod town;
#[path = "../../wire/generators/tracks/compile.rs"]
mod tracks;
#[path = "../../wire/generators/valley/compile.rs"]
mod valley;
#[path = "../../client/generators/winch/compile.rs"]
mod winch;

use crate::worker::{Choice, Request};
enum Bake {
    Fixed(fn() -> Vec<u8>),
    Site(fn() -> Result<Vec<u8>, u64>),
    Coast,
    Reserve,
}

use Bake::*;
const STEPS: &[(&str, &str, Bake)] = &[
    ("inlet", "Shaping the coast and rivers", Coast),
    ("biome", "Finding the island climate", Fixed(biome::bake)),
    ("reserve", "Measuring the high ground", Reserve),
    ("town", "Growing the settlement", Site(town::try_bake)),
    (
        "basin",
        "Following the watershed",
        Fixed(basin::survey_installed),
    ),
    ("millrace", "Fitting the waterwheel", Fixed(millrace::bake)),
    ("haven", "Surveying fields and ponds", Fixed(haven::bake)),
    ("valley", "Raising the labyrinth", Site(valley::try_bake)),
    ("tracks", "Walking the passes", Fixed(tracks::bake)),
    ("grove", "Growing the woodland", Fixed(grove::bake)),
    ("lanes", "Connecting homes and trades", Fixed(lanes::bake)),
    (
        "regrowth",
        "Rooting ferns and shrubs",
        Fixed(regrowth::bake),
    ),
    (
        "husbandry",
        "Making paths to pasture",
        Site(husbandry::try_bake),
    ),
    (
        "commerce",
        "Tracing the island economy",
        Fixed(commerce::bake),
    ),
    (
        "daylight",
        "Tracing light across the hills",
        Fixed(daylight::bake),
    ),
    ("bedding", "Laying the stonework", Fixed(bedding::bake)),
    ("climbers", "Growing ivy", Fixed(climbers::bake)),
    ("cropland", "Tending the fields", Fixed(cropland::bake)),
    ("estuary", "Following the tide", Fixed(estuary::bake)),
    (
        "harbor",
        "Charting the anchorage",
        Fixed(|| harbor::bake(1927)),
    ),
    (
        "meadow",
        "Growing the meadows",
        Fixed(|| meadow::bake(16837)),
    ),
    ("mill", "Fitting the mill", Fixed(mill::bake)),
    ("winch", "Checking the mechanisms", Fixed(winch::bake)),
];

// Only an explicit physical rejection can request another plan. A failed
// invariant, corrupt bank or programming error always stops the whole build.
pub(super) fn compile(chart: &Chart, choices: Choice) -> Result<Option<Request>, String> {
    for (i, (name, message, bake)) in STEPS.iter().enumerate() {
        std::println!("STEP {}/{}  {message}", i + 2, STEPS.len() + 1);
        let start = std::time::Instant::now();
        let result = std::panic::catch_unwind(|| match bake {
            Fixed(run) => Ok(run()),
            Site(run) => run(),
            Coast => inlet::try_bake(|id| choices[usize::from(id != chart.seed)]),
            Reserve => reserve::try_bake(chart::bank("inlet").unwrap().unwrap()),
        })
        .map_err(|_| {
            format!(
                "Seed {} failed the {name} survey. Nothing was saved.",
                chart.seed
            )
        })?;
        let bytes = match result {
            Ok(bytes) => bytes,
            Err(id) => {
                return Ok(Some(Request {
                    id,
                    stage: name.to_string(),
                }));
            }
        };
        report(format_args!(
            "{name}: {} bytes in {:?}",
            bytes.len(),
            start.elapsed()
        ));
        chart.insert(name, bytes)?;
    }
    Ok(None)
}
