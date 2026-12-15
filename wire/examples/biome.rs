#[path = "../generators/biome/compile.rs"]
mod compiler;

fn main() {
    let dest = std::env::args_os().nth(1).expect("biome.pack path");
    std::fs::write(dest, compiler::bake()).unwrap();
}
