#[path = "../../generators/climbers/compile.rs"]
mod compiler;

fn main() {
    let path = std::env::args_os()
        .nth(1)
        .expect("destination for climbers.pack");
    std::fs::write(path, compiler::bake()).unwrap();
}
