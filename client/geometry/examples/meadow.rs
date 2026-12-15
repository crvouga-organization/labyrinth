use lab_paint::meadow as atlas;
#[path = "../../generators/meadow/compile.rs"]
mod compiler;

fn main() {
    compiler::build()
}
