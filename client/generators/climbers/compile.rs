//! Colonisation of standing masonry from damp joints and actual light.
//! A mature plant can seed other open sites in its immediate neighbourhood.
//! Neither the camera nor any route is an input to this compiler.
use lab_paint::{
    Dice,
    bedding::{self, climbers::*},
    horizon,
};
use wire::{Block, P, inlet, region, stream, valley, worlds};
mod shoot;
#[cfg(test)]
mod tests;

#[derive(Debug)]
struct Form {
    radius: f32,
    height: f32,
}
impl Form {
    fn measure(model: &Model) -> Self {
        let mut radius = 0f32;
        let mut height = 0f32;
        for m in model {
            for &[x, y, _] in &m.points {
                height = height.max(y);
                radius = radius.max(x.abs());
            }
        }
        Self { radius, height }
    }
}

// The eligibility test and the material treatment sample the same moisture
// retention. Direct light above the intervening stone governs flowering.
fn habitat(water: f32, light: f32, litter: f32) -> (usize, f32) {
    // A sunny wall loses water at the exposed leaf surface even when
    // the surrounding soil is damp. Cool fissures retain it longer.
    let retained = water * (1. - light * 0.40);
    let evergreen = (1. - (light - 0.19).abs()) * (0.30 + retained);
    let racemes = (light * 2.15).min(1.) * (0.14 + retained * 1.29);
    let bramble = (light * 1.80).min(1.) * (1.13 - retained);
    let scores = [evergreen, racemes, bramble];
    let family = (0..KINDS)
        .max_by(|&a, &b| scores[a].total_cmp(&scores[b]))
        .unwrap();
    let vigor = (scores[family] * (0.64 + litter * 0.54)).clamp(0., 1.);
    (family, vigor)
}

fn clear(seed: u64, at: P, radius: f32) -> bool {
    let lock = valley::lock::site(seed);
    let keep = radius + 0.32;
    valley::gates(seed)
        .iter()
        .chain([&lock.gate, &lock.shortcut])
        .all(|gate| {
            let (depth, across) = gate.offset(at);
            depth.abs() > keep + 1.4 || across > gate.half_width + 1.65 + keep
        })
        && valley::wicket::sites(seed)
            .iter()
            .all(|w| at.dist(w.center) > keep + valley::wicket::HALF * 2.)
        && at.dist(lock.plate) > keep + valley::lock::PAN
        && at.dist(lock.ballast) > keep + valley::lock::ROLL
}

struct Candidate {
    site: Root,
    at: P,
    chance: f32,
    draw: f32,
}
fn candidate(
    seed: u64,
    sky: &[u8],
    forms: &[Form],
    index: usize,
    r: &Block,
    page: &bedding::Page,
    side: i8,
) -> Option<Candidate> {
    let (axis, _, _) = bedding::axes(r);
    let run = axis.len();
    if run < 2.4 {
        return None;
    }
    let soil = page.courses[index].sides[usize::from(side > 0)];
    let id = (u64::from(r.center.x.to_bits()) << 32) | u64::from(r.center.z.to_bits());
    let mut dice = Dice(stream(seed ^ 0x696c6578, id ^ u64::from(side > 0)));
    let offset = (dice.between(-0.48, 0.48) * run * 1000.).round() as i16;
    let mut root = Root {
        wall: index as u16,
        model: 0,
        side,
        offset,
        grade: 0.,
        spread: 0,
        reach: 0,
    };
    let (at, normal) = root.frame(r);
    let foot = at + normal * 0.045;
    let q = at + normal * 1.35;
    root.grade = region::height(seed, foot.x, foot.z);
    let wall = r.top - root.grade;
    if wall < 1.6 || inlet::water(seed, foot).is_some() {
        return None;
    }
    let k = horizon::index(q)? * 2;
    let shadow = sky[k] as f32 * (horizon::RANGE / 255.);
    let lit = ((r.top - shadow) / wall).clamp(0., 1.);
    let aspect = normal
        .dot(wire::p(horizon::SUN[0], horizon::SUN[2]).unit())
        .max(0.);
    let sky_view = 1. - (sky[k + 1] as f32 / 255.);
    let light = 0.56 * sky_view + 0.44 * aspect * lit;
    let land = inlet::soil(seed, q);
    let wet = soil.seep as f32 / 255.;
    let (kind, vigor) = habitat(wet, light, land.cover);
    let model = kind * FORMS + (dice.r() * FORMS as f32) as usize;
    let form = &forms[model];
    root.model = model as u8;
    // Keep the whole fan on its own support, away from intersecting
    // returns. Leave space for unsupported tips during a gust.
    let margin = run - (offset as f32 * 0.001).abs() - 0.96;
    let mature = (0.47 + vigor * 0.72) * dice.between(0.76, 1.22);
    let width = (mature * dice.between(0.84, 1.16))
        .min(margin / form.radius)
        .min(1.50);
    let mut height = (mature * form.height * dice.between(0.86, 1.26)).min(wall + 0.26);
    // Stems cannot pass through the underside of a loaded stone springer.
    for rib in &page.arches {
        if rib.support.contains(&(index as u16))
            && (rib.center - at).dot(normal) > 0.
            && (rib.center - at).dot(rib.along()).abs()
                < width * form.radius + GUST + rib.depth * bedding::arches::FLARE
        {
            height = height.min(rib.spring - 0.22 * rib.lift - GUST - root.grade);
        }
    }
    root.spread = (width * 1000.).floor() as u16;
    root.reach = (height / form.height * 1000.).floor() as u16;
    if root.spread < 320 || root.reach < 260 || !clear(seed, at, width * form.radius) {
        return None;
    }
    let reach = width * form.radius + GUST;
    let span = axis.unit() * reach;
    let centre = at + normal * 0.12;
    if valley::walls(seed).iter().enumerate().any(|(j, b)| {
        let delta = b.center - centre;
        j != index
            && delta.x.abs() < b.half.x + span.x.abs() + 0.18
            && delta.z.abs() < b.half.z + span.z.abs() + 0.18
    }) {
        return None;
    }
    let chance = vigor * vigor * (0.31 + 0.39 * land.cover);
    Some(Candidate {
        site: root,
        at,
        chance,
        draw: dice.r(),
    })
}

fn page(seed: u64, sky: &[u8], forms: &[Form], survey: &bedding::Page) -> Vec<Root> {
    let mut sites = Vec::new();
    for (i, r) in valley::walls(seed).iter().enumerate() {
        for side in [-1, 1] {
            if let Some(site) = candidate(seed, sky, forms, i, r, survey, side) {
                sites.push(site);
            }
        }
    }
    // Primary recruitment is sparse. The second cohort shares the rain
    // of seed from established plants in its ecological niche. Evaluate
    // the entire first cohort before the second so packing order is inert.
    let parents: Vec<_> = sites
        .iter()
        .filter(|c| c.draw < c.chance * 0.68)
        .map(|c| (c.at, c.site.model as usize / FORMS))
        .collect();
    sites
        .into_iter()
        .filter_map(|c| {
            let mut pressure = 0.;
            for &(q, kind) in &parents {
                if kind != c.site.model as usize / FORMS {
                    continue;
                }
                let delta = q - c.at;
                let d2 = delta.dot(delta);
                if d2 < 18. * 18. {
                    pressure += 1. - d2 / (18. * 18.);
                }
            }
            (c.draw < c.chance * (0.68 + pressure.min(3.) * 0.61)).then_some(c.site)
        })
        .collect()
}

pub fn bake() -> Vec<u8> {
    let sky = wire::content::read(
        "daylight",
        include_bytes!("../../../content/current/daylight.pack"),
        horizon::FORMAT,
        13_107_240,
    )
    .expect("daylight");
    let walls = wire::content::read(
        "bedding",
        include_bytes!("../../../content/current/bedding.pack"),
        bedding::MAGIC,
        bedding::LIMIT,
    )
    .expect("bedding");
    let models: Vec<_> = (0..FORMS * KINDS).map(shoot::model).collect();
    let forms: Vec<_> = models.iter().map(Form::measure).collect();
    let mut out = vec![0; table()];
    bincode::serialize_into(&mut out, &models).unwrap();
    let mut pages = Vec::new();
    for (i, &seed) in worlds::installed().iter().enumerate() {
        let fit = bedding::read(&walls, seed).unwrap();
        let data = &sky[i * horizon::BYTES..(i + 1) * horizon::BYTES];
        let roots = page(seed, data, &forms, &fit);
        let mut counts = [0; KINDS];
        for f in &roots {
            counts[f.model as usize / FORMS] += 1;
        }
        eprintln!(
            "climbers {seed} {} of {} sides {counts:?}",
            roots.len(),
            fit.courses.len() * 2
        );
        let start = out.len() as u32;
        out[i * 4..i * 4 + 4].copy_from_slice(&start.to_le_bytes());
        bincode::serialize_into(&mut out, &(seed, &roots)).unwrap();
        pages.push(roots);
    }
    let end = out.len() as u32;
    out[table() - 4..table()].copy_from_slice(&end.to_le_bytes());
    for (roots, &seed) in pages.iter().zip(worlds::installed()) {
        let (_, placed) = read(&out, seed).unwrap();
        assert_eq!(roots, &placed);
    }
    let mut bank = MAGIC.to_vec();
    bank.extend_from_slice(&out);
    bank.extend_from_slice(blake3::hash(&bank).as_bytes());
    assert!(bank.len() <= LIMIT);
    bank
}
