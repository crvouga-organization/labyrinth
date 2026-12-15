#[path = "../generators/millrace/compile.rs"]
mod compiler;

fn main() {
    let path = std::env::args_os()
        .nth(1)
        .expect("destination for millrace.pack");
    std::fs::write(path, compiler::bake()).unwrap();
}
