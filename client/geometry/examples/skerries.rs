use lab_paint::skerries as bank;
#[path = "../../generators/skerries/compile.rs"]
mod compiler;

fn main() {
    compiler::build()
}
