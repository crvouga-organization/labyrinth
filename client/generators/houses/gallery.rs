//! Parallel projection of the very same geometry used in the game.
//! Keep this a contact sheet. Every decision still needs a first-person check.
use std::{fmt::Write, fs, path::PathBuf, time::Instant};
fn main() -> Result<(), Box<dyn std::error::Error>> {
    let mut seeds = std::env::args()
        .skip(1)
        .map(|s| s.parse::<u64>())
        .collect::<Result<Vec<_>, _>>()?;
    if seeds.is_empty() {
        seeds.extend(0..houses::VARIANTS)
    }
    let start = Instant::now();
    let dir = PathBuf::from(env!("CARGO_MANIFEST_DIR")).join("../../../.local/review/houses");
    fs::create_dir_all(&dir)?;
    let mut html = String::from(
        "<!doctype html><meta charset=utf-8><title>Mill quarter · frontage studies</title><style>body{font:16px system-ui;color:#414338;background:#f7f3e7;margin:4%}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(240px,1fr));gap:20px}figure{margin:0}svg{width:100%}figcaption{color:#685d46}</style><h1>Mill quarter</h1><p>Orthographic studies · 1 grid unit = 1 metre · check doors and rooflines in play</p>",
    );
    for seed in seeds {
        write!(html, "<h2>Construction seed {seed}</h2><main>")?;
        for (i, lot) in houses::lots(seed).into_iter().enumerate() {
            let mut b = houses::Facade::make(lot);
            let triangles = b.triangles();
            let plaster = if lot.sage { "ecc181" } else { "f7d69f" };
            let (r, h) = (lot.half, lot.height);
            write!(
                html,
                r##"<figure><svg viewBox="-3.75 -5.5 7.5 5.75"><path d="M-{r} 0V-{h}H{r}V0" fill="#{plaster}"/>"##
            )?;
            b.faces.sort_by(|a, b| {
                let z =
                    |pts: &Vec<[f32; 3]>| pts.iter().map(|p| p[2]).sum::<f32>() / pts.len() as f32;
                z(&a.1).total_cmp(&z(&b.1))
            });
            for (c, p) in b.faces {
                write!(html, "<polygon fill='#{c:06x}' points='")?;
                for [x, y, d] in p {
                    write!(html, "{:.3},{:.3} ", x + d * 0.22, -y + d * 0.16)?;
                }
                html.push_str("'/>");
            }
            write!(
                html,
                "</svg><figcaption>Lot {} · {:.2} × {h:.2} m · {triangles} triangles</figcaption></figure>",
                i + 1,
                r * 2.
            )?;
        }
        html.push_str("</main>");
        println!("seed={seed} bytes={}", houses::bake(seed).len());
    }
    let path = dir.join("index.html");
    fs::write(&path, html)?;
    println!(
        "{} in {:.1} ms",
        path.canonicalize()?.display(),
        start.elapsed().as_secs_f64() * 1000.
    );
    Ok(())
}
