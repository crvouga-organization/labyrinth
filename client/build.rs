// Cargo caches these per target directory. No generator dependency reaches the game.
fn main() {
    println!("cargo:rerun-if-changed=build.rs");
    let out = std::path::PathBuf::from(std::env::var_os("OUT_DIR").unwrap());
    let mut bytes = 0;
    for n in 0..houses::VARIANTS {
        let data = houses::bake(n);
        bytes += data.len();
        std::fs::write(out.join(format!("houses-{n}.bin")), data).unwrap();
    }
    assert!(
        bytes <= 2_000_000,
        "{bytes} B for cottage fronts. Check cargo test -p houses"
    );
}
