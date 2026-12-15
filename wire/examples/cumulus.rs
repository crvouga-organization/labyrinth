// This tooling target uses the small wire dependencies. It is never linked into play.
#[path = "../../client/generators/cumulus/compile.rs"]
mod compiler;

fn main() {
    compiler::build();
}
