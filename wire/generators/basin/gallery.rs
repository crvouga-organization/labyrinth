//! A standalone comparison of the ordinary grass field and the baked soil.
//! Include the raw values used for the plate, not a second simulation.
use super::{ROWS, Vertex, WIDTH, quantize};
use std::fmt::Write;

pub fn row(html: &mut String, seed: u64, vertices: &[Vertex]) {
    write!(html, r#"<section><h2>Seed {seed}</h2><div class="maps"></div><output>Point at a map for coordinates and values.</output><script type="application/octet-stream">"#).unwrap();
    for v in vertices {
        write!(
            html,
            "{:08x}{:02x}{:02x}{:02x}{:02x}",
            v.sample.h.to_bits(),
            quantize(v.sample.climate),
            v.runoff,
            quantize(v.silt),
            v.damp
        )
        .unwrap();
    }
    html.push_str("</script></section>");
}

pub fn finish(rows: String) -> String {
    include_str!("gallery.html")
        .replace("$WIDTH", &WIDTH.to_string())
        .replace("$ROWS", &ROWS.to_string())
        .replace("$WEST", &wire::basin::WEST.to_string())
        .replace("$SOUTH", &wire::basin::SOUTH.to_string())
        .replace("$STEP", &wire::region::STEP.to_string())
        .replace("$SEA", &wire::harbor::SEA.to_string())
        .replace("$MAPS", &rows)
}
