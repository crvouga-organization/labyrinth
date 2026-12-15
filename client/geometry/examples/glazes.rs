//! Explicitly baked, paired colour and normal pages. No scan decoder in Bevy.
use std::{path::Path, process::Command};

const SIZE: usize = 15_728_480;

fn main() {
    let root = Path::new(env!("CARGO_MANIFEST_DIR")).join("../..");
    let dest = std::env::args_os().nth(1).expect("glazes OUTPUT");
    let body = Path::new(&dest).with_extension("tmp");
    let interpreter = std::env::var_os("LAB_SCAN_PYTHON")
        .map(std::path::PathBuf::from)
        .unwrap_or_else(|| root.join(".local/scans/bin/python"));
    let status = Command::new(interpreter)
        .arg(root.join("client/generators/glazes/compile.py"))
        .arg(&body)
        .env("OPENBLAS_NUM_THREADS", "1")
        .status()
        .expect("see client/generators/glazes/README.md to install the offline importer");
    assert!(
        status.success(),
        "check the source receipts and scan cache above"
    );
    let mut pack = Vec::with_capacity(SIZE + 40);
    pack.extend(b"MILLj001");
    let pixels = std::fs::read(&body).expect("read compiled scan pages");
    assert_eq!(pixels.len(), SIZE, "incomplete colour and relief bank");
    std::fs::remove_file(body).unwrap();
    pack.extend(pixels);
    pack.extend(blake3::hash(&pack).as_bytes());
    std::fs::write(dest, pack).unwrap();
}
