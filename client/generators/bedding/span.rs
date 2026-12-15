//! A transverse rib braces a pair of tall slender walls in a straight cut.
//! Pick the most heavily loaded stations first. A return wall is already
//! braced. At a junction there is no second springing point.
use lab_paint::bedding::{
    Fit,
    arches::{CLEAR, FLARE, Rib, SEAT},
    axes,
};
use std::collections::BTreeMap;
use wire::{
    P, grove, p, region, regrowth,
    valley::{self, grid},
};

fn key(q: P) -> (i32, i32) {
    (q.x.round() as i32, q.z.round() as i32)
}

fn moving(seed: u64, q: P) -> bool {
    let site = valley::lock::site(seed);
    valley::gates(seed)
        .iter()
        .chain([&site.gate, &site.shortcut])
        .any(|gate| gate.center.dist(q) < 8.)
        || [site.plate, site.ballast].iter().any(|s| s.dist(q) < 7.)
        || valley::wicket::sites(seed)
            .iter()
            .any(|s| s.center.dist(q) < 8.)
}

fn headroom(seed: u64, q: P, north: bool, depth: f32, span: f32) -> f32 {
    // The court is made from 2 m triangles. Bound the entire area below
    // this member by including every terrain vertex touching its rectangle.
    let (hx, hz) = if north { (depth, span) } else { (span, depth) };
    let axis = |a: f32, h: f32| ((a - h) * 0.5).floor() as i32..=((a + h) * 0.5).ceil() as i32;
    let mut top = f32::NEG_INFINITY;
    for x in axis(q.x, hx) {
        for z in axis(q.z, hz) {
            top = top.max(region::height(seed, x as f32 * 2., z as f32 * 2.));
        }
    }
    top + CLEAR
}

fn room(seed: u64, r: &Rib) -> bool {
    let near = |at: P, buffer: f32| {
        let u = at - r.center;
        u.dot(r.across()).abs() < r.radius + buffer
            && u.dot(r.along()).abs() < r.depth * FLARE + buffer
    };
    if regrowth::all(seed).iter().any(|&a| {
        a.base + a.height() > r.spring - 0.22 * r.lift
            && near(
                a.pos,
                regrowth::form(a.model).radius * a.scale + grove::SWAY,
            )
    }) {
        return false;
    }
    let (tx, tz) = region::key(r.center);
    for x in tx - 1..=tx + 1 {
        for z in tz - 1..=tz + 1 {
            if grove::trees(seed, (x, z))
                .iter()
                .any(|t| near(t.pos, t.height * 0.68 + grove::SWAY))
            {
                return false;
            }
        }
    }
    true
}

pub(super) fn fit(seed: u64, courses: &mut [Fit]) -> Vec<Rib> {
    let walls = valley::walls(seed);
    let bearings: BTreeMap<_, _> = walls
        .iter()
        .enumerate()
        .filter(|(_, w)| w.half.x.max(w.half.z) >= 0.5 * grid::SPAN)
        .map(|(i, w)| (key(w.center), i))
        .collect();
    let mut proposals = Vec::new();
    for (bay, &cell) in valley::bays(seed).iter().enumerate() {
        if cell & grid::ACTIVE == 0 {
            continue;
        }
        let north = match cell & 15 {
            5 => true, // both east and west traversable
            10 => false,
            _ => continue,
        };
        let q = grid::centre(bay);
        if grid::inside_yard(q) || moving(seed, q) {
            continue;
        }
        let axis = if north { p(0., 1.) } else { p(1., 0.) };
        let [Some(&a), Some(&b)] =
            [-1., 1.].map(|s| bearings.get(&key(q + axis * (s * grid::SPAN * 0.5))))
        else {
            continue;
        };
        let [left, right] = [a, b].map(|i| axes(&walls[i]).2);
        let radius = 0.5 * (grid::SPAN - left - right) + SEAT;
        let center = q + axis * ((left - right) * 0.5);
        let wet = (courses[a].sides[1].seep as f32 + courses[b].sides[0].seep as f32) / 510.;
        let slenderness =
            |i: usize, thickness: f32| (walls[i].top - courses[i].foot) / (2. * thickness);
        let demand = slenderness(a, left).max(slenderness(b, right)) * (1. + 0.18 * wet);
        if demand < 3.1 {
            continue;
        }
        let depth = (0.15 * demand + 0.125).clamp(0.55, 1.42);
        // A wider span under the same line load needs more rise to limit
        // lateral thrust (wL²/8H). Keep a full bearing below both copings.
        let underside = headroom(seed, center, north, depth * FLARE, radius);
        let available = walls[a].top.min(walls[b].top) - underside - 0.16;
        let lift = (radius * radius * (0.175 + 0.013 * demand))
            .min(3.1)
            .min(available / 0.59);
        if lift < 1.26 {
            continue;
        }
        let model =
            (wet * 3.25).min(2.) as u8 * 3 + ((radius / lift - 0.8) * 2.5).clamp(0., 2.) as u8;
        let rib = Rib {
            bay: bay as u16,
            support: [a as u16, b as u16],
            model,
            north,
            center,
            radius,
            spring: underside + 0.22 * lift,
            lift,
            depth,
        };
        if rib.valid(seed) && room(seed, &rib) {
            proposals.push((demand, rib));
        }
    }
    proposals.sort_by(|a, b| b.0.total_cmp(&a.0));
    let mut ribs: Vec<Rib> = Vec::new();
    for (demand, rib) in proposals {
        let spacing = if demand >= 5.4 {
            grid::SPAN * 0.9
        } else {
            grid::SPAN * 1.65
        };
        if ribs
            .iter()
            .any(|other| other.center.dist(rib.center) < spacing)
        {
            continue;
        }
        for i in rib.support {
            courses[i as usize].growth = 0;
        }
        ribs.push(rib);
    }
    ribs.sort_by_key(|r| r.bay);
    ribs
}
