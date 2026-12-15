//! Set LAB_FRAME_COST=1 to profile a native walk or interactive launch.
//! Render spans overlap. Keep their timings separate from the frame interval.
use bevy::prelude::*;

pub(super) struct FrameCost;

impl Plugin for FrameCost {
    fn build(&self, _app: &mut App) {
        #[cfg(not(target_arch = "wasm32"))]
        if std::env::var("LAB_FRAME_COST").as_deref() == Ok("1") {
            _app.add_plugins(bevy::render::diagnostic::RenderDiagnosticsPlugin)
                .init_resource::<native::Samples>()
                .add_systems(First, native::begin)
                .add_systems(Last, native::end);
        }
    }
}

#[cfg(not(target_arch = "wasm32"))]
mod native {
    use super::*;
    use crate::Game;
    use bevy::diagnostic::DiagnosticsStore;
    use std::{collections::BTreeMap, time::Instant};

    #[derive(Resource, Default)]
    pub(super) struct Samples {
        start: Option<Instant>,
        last_render: Option<Instant>,
        values: BTreeMap<String, Vec<f64>>,
    }

    impl Samples {
        fn add(&mut self, name: &str, value: f64) {
            if let Some(values) = self.values.get_mut(name) {
                values.push(value);
            } else {
                self.values.insert(name.into(), vec![value]);
            }
        }
    }

    pub(super) fn begin(mut samples: ResMut<Samples>) {
        samples.start = Some(Instant::now());
    }

    pub(super) fn end(
        game: Res<Game>,
        time: Res<Time<Real>>,
        diagnostics: Res<DiagnosticsStore>,
        mut samples: ResMut<Samples>,
        mut exit: MessageReader<AppExit>,
    ) {
        if game.start.elapsed().as_secs_f32() <= 2. {
            return;
        }
        let update = samples.start.unwrap().elapsed().as_secs_f64() * 1000.;
        samples.add("main_schedule_ms", update);
        samples.add("frame_interval_ms", time.delta_secs_f64() * 1000.);
        // Bevy stamps a whole batch together. GPU results can arrive late,
        // so count new measurements once, never repeat a stale value.
        let mut latest = samples.last_render;
        for d in diagnostics.iter() {
            let path = d.path().as_str();
            if !path.starts_with("render/") {
                continue;
            }
            if let Some(m) = d.measurement()
                && Some(m.time) > samples.last_render
            {
                samples.add(path, m.value);
                latest = latest.max(Some(m.time));
            }
        }
        samples.last_render = latest;
        if exit.read().next().is_none() && samples.values["frame_interval_ms"].len() < 32_768 {
            return;
        }
        for (name, mut values) in std::mem::take(&mut samples.values) {
            values.sort_unstable_by(f64::total_cmp);
            let n = values.len();
            println!(
                "profile {name} n={n} p50={:.3} p95={:.3} p99={:.3}",
                values[n / 2],
                values[n * 95 / 100],
                values[n * 99 / 100]
            );
        }
    }
}
