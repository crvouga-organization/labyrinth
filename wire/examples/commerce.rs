#[path = "../generators/commerce/compile.rs"]
mod compiler;

fn main() {
    let dest = std::env::args_os().nth(1).expect("commerce.pack path");
    std::fs::write(dest, compiler::bake()).unwrap();
}
