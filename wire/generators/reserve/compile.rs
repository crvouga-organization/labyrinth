//! Reserve connected land before the first plot. This stage never picks
//! another seed. A rejection carries the deficient geometric measurement.
use std::{env, fs, path::Path};
use wire::{P, harbor::SEA, p, stream, valley::grid::*};

#[path = "../inlet/bays.rs"]
#[allow(dead_code)] // The inlet also tests port candidates before handing us the winning shore.
mod bays;
use wire::inlet::format;
mod openings;
mod topology;
use topology::*;

const MAGIC: &[u8; 8] = b"MILLr102";

fn cm(h: f32) -> f32 {
    (h * 100.).round() * 0.01
}
fn site(page: format::Page<'_>, q: P) -> (f32, bool) {
    let t = format::Triangle::at(q).unwrap();
    (page.ground(t), page.water(t).is_some())
}

struct Survey {
    seed: u64,
    page: Vec<u8>,
    problems: Vec<String>,
}

impl Survey {
    fn read(seed: u64, page: format::Page<'_>) -> Self {
        let mut problems = vec![];
        let point = |q: P| site(page, q);
        let y = |q: P| point(q).0;
        let mask = bays::on_terrain(point);
        let centre_cell = index(p(0., 0.)).unwrap();
        let n = mask.iter().filter(|&&b| b).count();
        let mut bytes = seed.to_le_bytes().to_vec();
        if n < bays::MIN_BAYS || !mask[centre_cell] {
            problems.push(format!("only {n} connected cargo bays"));
            return Self {
                seed,
                page: bytes,
                problems,
            };
        }
        let ground = (0..BAYS).map(|i| y(centre(i))).collect::<Vec<_>>();
        let (zones, records) = match bands(&mask, &ground) {
            Ok(series) => series,
            Err(reason) => {
                problems.push(reason);
                return Self {
                    seed,
                    page: bytes,
                    problems,
                };
            }
        };
        let thickness = margins(&mask);
        let bank = page.site().origin;
        let gap = (0..BAYS)
            .filter(|&i| mask[i])
            .map(|i| {
                let d = centre(i) - bank;
                (d.x.abs() - format::HALF.x - 4.)
                    .max(0.)
                    .hypot((d.z.abs() - format::HALF.z - 4.).max(0.))
            })
            .fold(f32::INFINITY, f32::min);
        if gap < 90. - 1e-3_f32 {
            problems.push(format!("settlement gap {gap:.1} m"));
        }
        for (k, c) in records.iter().enumerate() {
            let zone = k + 1;
            println!(
                "RING {seed} {zone} {} {} {} {} {} {:.2} {:.1}",
                c.total,
                c.core,
                c.depth * 8,
                c.courts,
                c.branches,
                c.relief,
                c.second
            );
        }
        let selected = match openings::select(seed, page, &mask, &thickness, &ground) {
            Ok(selected) => selected,
            Err(reason) => {
                problems.push(reason);
                return Self {
                    seed,
                    page: bytes,
                    problems,
                };
            }
        };
        let core = wave(centre_cell, |i| mask[i]);
        let (i, j) = (selected.first, selected.lock);
        let q = centre(i) - selected.axis * (SPAN / 2.);
        let l = centre(j) + p(0., 4.);
        let first = y(q);
        let base = selected.head;
        let depth = core
            .iter()
            .filter(|&&v| v != usize::MAX)
            .max()
            .copied()
            .unwrap()
            * 8;
        let pinch = width(&thickness, i, j).min(width(&thickness, j, centre_cell));
        let via = wave(i, |k| mask[k])[j] + core[j];
        if pinch < 6.4 || depth < 160 {
            problems.push(format!("only {pinch:.1} m clear, {depth} m deep"));
        }
        let shoulder = if y(l + p(10., -4.)) < y(l - p(10., 4.)) {
            1.
        } else {
            -1.
        };
        println!(
            "LAND {seed} {} {} {pinch:.1} {depth} {:.1} {} {} {} {} {}",
            n,
            n * 64,
            gap,
            q.x,
            q.z,
            l.x,
            l.z,
            via * 8
        );
        for v in [
            q.x,
            q.z,
            cm(first),
            l.x,
            l.z,
            base,
            shoulder,
            selected.axis.x,
            selected.axis.z,
            selected.recess,
        ] {
            bytes.extend(v.to_le_bytes());
        }
        bytes.extend(zones);
        bytes.extend(selected.upper);
        Self {
            seed,
            page: bytes,
            problems,
        }
    }
}

fn study(data: &[u8]) -> Result<Vec<u8>, u64> {
    assert_eq!(&data[..8], format::FORMAT);
    let (body, tail) = data.split_at(data.len() - 32);
    assert_eq!(blake3::hash(body).as_bytes(), tail);
    let records = &body[8..];
    assert!(records.len().is_multiple_of(format::PAGE) && !records.is_empty());
    let mut out = MAGIC.to_vec();
    let mut failure = None;
    for row in records.chunks_exact(format::PAGE) {
        let seed = u64::from_le_bytes(row[..8].try_into().unwrap());
        let result = Survey::read(seed, format::Page(row));
        for reason in &result.problems {
            eprintln!("REJECT {} {reason}", result.seed);
        }
        if !result.problems.is_empty() {
            failure.get_or_insert(seed);
        }
        out.extend(result.page);
    }
    if let Some(seed) = failure {
        return Err(seed);
    }
    out.extend(blake3::hash(&out).as_bytes());
    Ok(out)
}

pub fn build() {
    let mut args = env::args_os().skip(1);
    let out = args
        .next()
        .expect("reserve OUTFILE or reserve --study INLET");
    if out == "--study" {
        let bytes = fs::read(args.next().expect("scratch inlet bank")).unwrap();
        let measured = study(&bytes).expect("unfit maze reservation");
        if let Some(dest) = args.next() {
            fs::write(dest, measured).unwrap();
        }
    } else {
        assert!(args.next().is_none());
        let bytes =
            fs::read(Path::new(env!("CARGO_MANIFEST_DIR")).join("../content/current/inlet.pack"))
                .unwrap();
        fs::write(out, bake(&bytes)).unwrap();
    }
}

pub fn bake(inlet: &[u8]) -> Vec<u8> {
    try_bake(inlet).expect("unfit maze reservation")
}

pub fn try_bake(inlet: &[u8]) -> Result<Vec<u8>, u64> {
    let data = study(inlet)?;
    assert_eq!(
        data.len(),
        40 + (48 + 2 * BAYS) * wire::worlds::installed().len()
    );
    for (k, row) in data[8..data.len() - 32]
        .chunks_exact(48 + 2 * BAYS)
        .enumerate()
    {
        assert_eq!(row[..8], wire::worlds::id(k).to_le_bytes());
    }
    Ok(data)
}
