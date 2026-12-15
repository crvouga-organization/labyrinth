use std::{
    env, fs,
    path::{Path, PathBuf},
};

fn collect(dir: &Path, files: &mut Vec<PathBuf>) {
    for e in fs::read_dir(dir).unwrap() {
        let path = e.unwrap().path();
        if path.is_dir() {
            collect(&path, files)
        } else if matches!(
            path.file_name().and_then(|n| n.to_str()),
            Some("fixture.rs" | "pack.json")
        ) {
            files.push(path);
        }
    }
}

fn main() {
    println!("cargo:rerun-if-changed=packs");
    let mut files = vec![];
    collect(Path::new("packs"), &mut files);
    files.sort();
    let mut cases = String::new();
    let mut packs = String::from("&[");
    for (i, path) in files.into_iter().enumerate() {
        if path.ends_with("fixture.rs") {
            // Keep readable test filters even for paths like a_b/c and a/b_c.
            let name = path
                .parent()
                .unwrap()
                .to_str()
                .unwrap()
                .replace(|c: char| !c.is_ascii_alphanumeric(), "_");
            cases += &format!(
                "#[path={:?}] mod case_{i}_{name};\n",
                path.canonicalize().unwrap()
            );
        } else {
            let rel = path.to_str().unwrap().replace('\\', "/");
            packs += &format!(
                "({rel:?},include_str!(concat!(env!(\"CARGO_MANIFEST_DIR\"),\"/{rel}\"))),"
            );
        }
    }
    let out = PathBuf::from(env::var_os("OUT_DIR").unwrap());
    fs::write(out.join("cases.rs"), cases).unwrap();
    fs::write(out.join("packs.rs"), packs + "]").unwrap();
}
