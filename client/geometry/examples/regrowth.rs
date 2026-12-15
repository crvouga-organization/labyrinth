//! Emits a common, spatially indexed survey for graphics and collision.
#[path = "../../generators/regrowth/compile.rs"]
mod compiler;
fn main() {
    compiler::build();
}
