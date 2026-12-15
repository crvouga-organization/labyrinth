#[path = "../../generators/bower/compile.rs"]
mod compiler;
#[path = "../../src/bower/format.rs"]
mod format;
#[path = "../../generators/bower/study.rs"]
mod study;

fn main() {
    let out = std::env::args_os()
        .nth(1)
        .expect("destination for bower.pack");
    if out == "--study" {
        study::render();
    } else {
        std::fs::write(out, compiler::build()).unwrap();
    }
}
