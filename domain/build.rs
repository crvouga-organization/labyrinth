use std::{env, fs, path::Path};
fn collect(dir: &Path, rows: &mut Vec<String>) {
    for e in fs::read_dir(dir).unwrap() {
        let path = e.unwrap().path();
        if path.is_dir() {
            collect(&path, rows)
        } else if path.file_name().unwrap() == "pack.json" {
            let rel = path.to_str().unwrap().replace('\\', "/");
            rows.push(format!(
                "({rel:?},include_str!(concat!(env!(\"CARGO_MANIFEST_DIR\"),\"/{rel}\")))"
            ));
        }
    }
}
fn cases(dir: &Path, files: &mut Vec<String>) {
    for e in fs::read_dir(dir).unwrap() {
        let p = e.unwrap().path();
        if p.is_dir() {
            cases(&p, files)
        } else if p.file_name().unwrap() == "fixture.rs" {
            let name = p
                .parent()
                .unwrap()
                .to_str()
                .unwrap()
                .replace(['/', '-', '\\'], "_");
            files.push(format!(
                "#[path={:?}] mod {name};",
                p.canonicalize().unwrap()
            ));
        }
    }
}
fn main() {
    println!("cargo:rerun-if-changed=packs");
    let mut rows = vec![];
    collect(Path::new("packs"), &mut rows);
    rows.sort();
    let mut tests = vec![];
    cases(Path::new("packs"), &mut tests);
    tests.sort();
    fs::write(
        Path::new(&env::var("OUT_DIR").unwrap()).join("cases.rs"),
        tests.join("\n"),
    )
    .unwrap();
    fs::write(
        Path::new(&env::var("OUT_DIR").unwrap()).join("packs.rs"),
        format!("&[{}]", rows.join(",")),
    )
    .unwrap();
}
