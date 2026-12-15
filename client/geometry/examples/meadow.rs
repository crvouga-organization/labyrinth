#[path = "../../src/wild/atlas.rs"]
mod atlas;
#[path = "../../generators/meadow/compile.rs"]
mod compiler;

fn main() {
    compiler::build()
}
