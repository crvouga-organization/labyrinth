//! Village inhabitants. Sculpt in Paint's +Z, then pose the uploaded parts facing -Z.
use super::*;
use std::f32::consts::{PI, TAU};

mod attention;
mod dress;
mod faces;
mod goods;
mod motion;

use Trade::*;

const SIDES: [f32; 2] = [-1., 1.];
const INK: u32 = 0x211d32;
const LINEN: u32 = 0xffedc8;
const ARM: f32 = 0.296;
const LEG: f32 = 0.395;

#[derive(Clone, Copy)]
enum Trade {
    Gardener,
    Courier,
    Potter,
    Miller,
}

impl Trade {
    // Coat, trim, complexion and hair.
    fn palette(self) -> (u32, u32, u32, u32) {
        match self {
            Gardener => (0xffc03c, 0x226d66, 0xf9af74, 0x783134),
            Courier => (0xf45443, 0xffbe59, 0xb56642, 0x292038),
            Potter => (0x535595, 0x79c6bc, 0xd98b5d, 0xffedd2),
            Miller => (0x82aa76, 0x34564a, 0xf0a06a, 0x963d25),
        }
    }

    fn shoulder(self) -> f32 {
        match self {
            Gardener => 0.209,
            Courier => 0.193,
            Potter => 0.221,
            Miller => 0.272,
        }
    }
}

#[derive(Clone, Copy)]
enum Joint {
    Upper,
    Lower,
    End,
}

#[derive(Clone, Copy)]
enum Part {
    Body,
    Hem,
    Head,
    Eyes,
    Iris(f32),
    Lids,
    Brows,
    Mouth,
    Arm(f32, Joint),
    Leg(f32, Joint),
    Load,
    Scarf,
    Apron,
    Drop(usize),
}

#[derive(Component)]
pub(super) struct Local {
    pub(super) index: usize,
    trade: Trade,
    part: Part,
}

pub(super) fn models() -> Vec<(Paint, Local)> {
    let mut models = Vec::new();
    for (index, trade) in [Gardener, Courier, Potter, Miller].into_iter().enumerate() {
        let mut add = |part| {
            let mut b = Paint::default();
            match part {
                Part::Head => faces::head(&mut b, trade),
                Part::Eyes => faces::eyes(&mut b, trade, None),
                Part::Iris(s) => faces::eyes(&mut b, trade, Some(s)),
                Part::Lids => faces::lids(&mut b),
                Part::Brows => faces::brows(&mut b, trade),
                Part::Mouth => faces::mouth(&mut b, trade),
                Part::Body => dress::body(&mut b, trade),
                Part::Hem => dress::hem(&mut b, trade),
                Part::Arm(side, joint) => dress::arm(&mut b, trade, side, joint),
                Part::Leg(_, joint) => dress::leg(&mut b, trade, joint),
                Part::Scarf => dress::scarf(&mut b),
                Part::Apron => dress::apron(&mut b),
                Part::Load => goods::load(&mut b, trade),
                Part::Drop(_) => b.oval(Vec3::ZERO, v(0.015, 0.034, 0.015), 0x96e8e6, 5),
            }
            models.push((b, Local { index, trade, part }));
        };
        for part in [
            Part::Body,
            Part::Hem,
            Part::Head,
            Part::Eyes,
            Part::Lids,
            Part::Brows,
            Part::Mouth,
            Part::Load,
        ] {
            add(part);
        }
        for s in SIDES {
            add(Part::Iris(s));
            for j in [Joint::Upper, Joint::Lower, Joint::End] {
                add(Part::Leg(s, j));
                add(Part::Arm(s, j));
            }
        }
        match trade {
            Gardener => (0..6).for_each(|i| add(Part::Drop(i))),
            Courier => add(Part::Scarf),
            Miller => add(Part::Apron),
            _ => {}
        }
    }
    models
}

/// Each client blends its own snapshots. The authority owns the path,
/// contact phase, activity and timing, including any interruptions.
pub(super) fn animate(
    game: Res<Game>,
    time: Res<Time>,
    mut actors: bevy::prelude::Local<[motion::Performance; RESIDENTS]>,
    mut parts: Query<(&Local, &mut Transform, &mut Visibility)>,
) {
    for (i, actor) in actors.iter_mut().enumerate() {
        actor.update(i, &game.residents[i], time.delta_secs(), game.map.seed);
        actor.observe(i, &game, time.delta_secs());
    }
    let seconds = game.view.tick as f32 / HZ as f32;
    for (part, mut transform, mut visibility) in &mut parts {
        let actor = &actors[part.index];
        if let Some(pose) = motion::pose(part, actor, seconds) {
            *transform = actor.root * pose;
            *visibility = Visibility::Inherited;
        } else {
            *visibility = Visibility::Hidden;
        }
    }
}

// A continuous elliptical shell with a flat facet front and centre. The colour
// belongs to the stretch of fabric or glaze above each ring.
fn shell(b: &mut Paint, q: Vec3, rings: &[(f32, f32, f32, u32)]) {
    let rim = |(y, w, d, _): (f32, f32, f32, u32)| -> [Vec3; 12] {
        std::array::from_fn(|i| {
            let (s, c) = ((i as f32 - 0.5) * TAU / 12.).sin_cos();
            q + v(w * s, y, d * c)
        })
    };
    let mut row = rim(rings[0]);
    b.face(&row, &[rings[0].3], -Y);
    for pair in rings.windows(2) {
        let next = rim(pair[1]);
        for i in 0..12 {
            let j = (i + 1) % 12;
            b.face(
                &[row[i], row[j], next[j], next[i]],
                &[pair[0].3],
                row[i] - q - Y * pair[0].0,
            );
        }
        row = next;
    }
    b.face(&row, &[rings.last().unwrap().3], Y);
}

// A tapered fold with a raised centre, used for locks, leaves and ribbon ends.
fn fold(b: &mut Paint, a: Vec3, mid: Vec3, tip: Vec3, span: Vec3, ridge: Vec3, c: u32) {
    for edge in [mid - span, mid + span] {
        b.face(
            &[a, edge, mid + ridge],
            &[c, tint(c, 0.84), tint(c, 1.12)],
            ridge,
        );
        b.face(
            &[tip, edge, mid + ridge],
            &[tint(c, 0.74), tint(c, 0.84), c],
            ridge,
        );
    }
}

fn sun(b: &mut Paint, q: Vec3, r: f32, c: u32) {
    b.band(q, X, Y, r * 0.66, r, -1.09, PI + 1.09, c);
    b.oval(q, Vec3::splat(r * 0.34), c, 7);
}
