#[path = "../../generators/daylight/compile.rs"]
mod compiler;
use lab_paint::horizon as field;

fn main() {
    compiler::build()
}
