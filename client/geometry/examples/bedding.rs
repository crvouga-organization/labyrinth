#[path = "../../generators/bedding/compile.rs"]
mod compiler;

fn main() {
    let path = std::env::args_os()
        .nth(1)
        .expect("destination for bedding.pack");
    std::fs::write(path, compiler::bake()).unwrap();
}
